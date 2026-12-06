using UnityEngine;

namespace LaFinca.Vehicles
{
    [AddComponentMenu("Midgard Drive/Vehicle Wheel Binding")]
    [HelpURL(VehicleDocumentationLinks.VehicleWheelBinding)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WheelCollider))]
    public sealed class VehicleWheelBinding : MonoBehaviour
    {
        [Header("References")]
        [SerializeField]
        private WheelCollider wheelCollider;

        [SerializeField]
        private Transform wheelVisual;

        [Header("Wheel Role")]
        [SerializeField]
        private bool canDrive = true;

        [SerializeField]
        private bool canSteer;

        [SerializeField]
        private bool canBrake = true;

        [SerializeField]
        private bool contributesGrounding = true;

        // The wheel's axle, separate from canSteer. WheelColliderVehicleMotor.ResolveWheelAxle is the only reader.
        [SerializeField, Tooltip("Axle this wheel belongs to. Auto: front if the wheel is ahead of the chassis pivot (local z >= 0), rear otherwise. Steering is set separately by Can Steer.")]
        private VehicleAxle axle = VehicleAxle.Auto;

        [Header("Wheel Physics")]
        [SerializeField, Min(0.01f)]
        private float radius = 0.48f;

        [SerializeField, Min(0.01f)]
        private float wheelMass = 30f;

        [SerializeField, Min(0f)]
        private float suspensionDistance = 0.34f;

        [SerializeField, Min(0f)]
        private float suspensionSpring = 25000f;

        [SerializeField, Min(0f)]
        private float suspensionDamper = 2800f;

        [SerializeField, Range(0f, 1f)]
        private float suspensionTargetPosition = 0.24f;

        // Defaults match WheelCollider's own built-in defaults, so writing these unconditionally in
        // ApplyAuthoringToCollider is a no-op for every prefab that has never authored a tip-over lever.
        [SerializeField]
        private float suspensionForceAppPointDistance;

        [SerializeField, Min(0f)]
        private float suspensionWheelDampingRate = 0.25f;

        [SerializeField, Min(0.01f)]
        private float forwardFrictionStiffness = 1.1f;

        [SerializeField, Min(0.01f)]
        private float sidewaysFrictionStiffness = 1.35f;

        // Defaults below are Unity's own values, so authoring stays byte-identical to pre-prefabs.
        [Header("Lateral Friction Curve")]
        [SerializeField, Min(0.01f)]
        private float sidewaysExtremumSlip = 0.2f;

        [SerializeField, Min(0.01f)]
        private float sidewaysExtremumValue = 1f;

        [SerializeField, Min(0.02f)]
        private float sidewaysAsymptoteSlip = 0.5f;

        [SerializeField, Min(0f)]
        private float sidewaysAsymptoteValue = 0.75f;

        [Header("Wheel Visual")]
        [SerializeField]
        private Vector3 visualRotationOffset = new(0f, 0f, 90f);

        [SerializeField]
        private bool syncWheelVisual = true;

        // The per-wheel override is the PRO component LaFinca.Vehicles.Pro.VehicleWheelSuspensionOverride now (one
        // AxleSuspensionProfile and its switch), read through IVehicleWheelSuspensionOverride by
        // TryGetSuspensionOverride below. Every serialization in the project held the values above with the override
        // off (verified on a818175: the four sample prefabs), so nothing was migrated.

        public WheelCollider WheelCollider => wheelCollider;
        public Transform WheelVisual => wheelVisual;
        public bool CanDrive => canDrive;
        public bool CanSteer => canSteer;
        public bool CanBrake => canBrake;
        public bool ContributesGrounding => contributesGrounding;
        public VehicleAxle Axle => axle;
        public bool IsGrounded => wheelCollider != null && wheelCollider.isGrounded;

        /// <summary>
        /// True, with this wheel's own suspension profile, when an override component
        /// (<see cref="IVehicleWheelSuspensionOverride"/>, e.g. the PRO VehicleWheelSuspensionOverride) on this
        /// GameObject is on. The motor reads it only while its axle profiles are on.
        /// </summary>
        public bool TryGetSuspensionOverride(out AxleSuspensionProfile profile)
        {
            if (TryGetComponent(out IVehicleWheelSuspensionOverride source)
                && (!(source is Behaviour behaviour) || behaviour.enabled)
                && source.TryGetSuspensionOverride(out profile))
            {
                return true;
            }

            profile = default;
            return false;
        }

        // Composed grip multipliers. Default 1 = neutral (no change).
        private float _aiGripMultiplier = 1f;
        private float _driftGripMultiplier = 1f;
        // AI-only forward/longitudinal grip multiplier. Default 1 = neutral; only ever raises,
        // same contract as _aiGripMultiplier.
        private float _aiLongitudinalGripMultiplier = 1f;
        // Surface profile multipliers resolved per wheel from the wheel's own ground hit. Default 1 = neutral asphalt.
        // The lateral value may fall below 1 — the AI handling clamp (Mathf.Max(1f,...)) deliberately never applies to
        // this path.
        private float _surfaceForwardGripMultiplier = 1f;
        private float _surfaceLateralGripMultiplier = 1f;
        // 0 = gripping, 1 = fully drifting, plus the breakaway targets to reach at 1. Default blend reproduces the
        // pre-stiffness-only behaviour.
        private float _driftAmount;
        private VehicleDriftBlend _driftBlend = VehicleDriftBlend.StiffnessOnly(1f);
        // Visual-only steer offset composed inside SyncVisualPose.
        private float _additionalVisualSteerDegrees;

        private void Awake()
        {
            EnsureReferences();

            if (wheelCollider == null)
            {
                Debug.LogError($"{nameof(VehicleWheelBinding)} requires a {nameof(WheelCollider)}.", this);
                enabled = false;
                return;
            }

            ApplyAuthoringToCollider();
            ApplyAuthoringVisualPose();
            SyncVisualPose();
        }

        internal void SetMotorTorque(float torque)
        {
            if (wheelCollider == null)
            {
                return;
            }

            wheelCollider.motorTorque = canDrive ? torque : 0f;
        }

        internal void SetBrakeTorque(float torque)
        {
            if (wheelCollider == null)
            {
                return;
            }

            wheelCollider.brakeTorque = canBrake ? torque : 0f;
        }

        /// <summary>
        /// The two-writer brake rule. Drive/braking torque and surface rolling resistance are summed into one write —
        /// the residual must never overwrite the service brake, and the service brake must never overwrite the
        /// residual. The residual applies even when <see cref="canBrake"/> is false: rolling resistance is surface drag
        /// acting on any rolling wheel, not service braking.
        /// </summary>
        internal void SetBrakeTorque(float serviceTorque, float residualTorque)
        {
            if (wheelCollider == null)
            {
                return;
            }

            wheelCollider.brakeTorque = (canBrake ? serviceTorque : 0f) + residualTorque;
        }

        internal void SetSteerAngle(float angle)
        {
            if (wheelCollider == null)
            {
                return;
            }

            wheelCollider.steerAngle = canSteer ? angle : 0f;
        }

        internal void SyncVisualPose()
        {
            if (!syncWheelVisual || wheelCollider == null || wheelVisual == null)
            {
                return;
            }

            wheelCollider.GetWorldPose(out var wheelPosition, out var wheelRotation);
            var visualRotation = wheelRotation * Quaternion.Euler(visualRotationOffset);
            if (_additionalVisualSteerDegrees != 0f)
            {
                // Steer exaggeration composed by this method, the wheel visual's single writer. Zero keeps the pose
                // identical to GetWorldPose.
                visualRotation = Quaternion.AngleAxis(_additionalVisualSteerDegrees, transform.up) * visualRotation;
            }
            wheelVisual.position = wheelPosition;
            wheelVisual.rotation = visualRotation;
        }

        // Presentation-owned visual steer offset (front-wheel divergence while sliding). Composed inside SyncVisualPose
        // only; physics (steerAngle) is never touched.
        public void SetAdditionalVisualSteerDegrees(float degrees) =>
            _additionalVisualSteerDegrees = degrees;

        // Writes the Hz+zeta-derived spring/damper onto this wheel's own authored fields so ApplyAuthoringToCollider
        // stays the single application path to the WheelCollider -- never a second writer.
        public void ApplyDerivedSuspension(
            float spring, float damper, float travelDistance, float targetPosition,
            float forceAppPointDistance, float wheelDampingRate)
        {
            suspensionSpring = spring;
            suspensionDamper = damper;
            suspensionDistance = travelDistance;
            suspensionTargetPosition = targetPosition;
            suspensionForceAppPointDistance = forceAppPointDistance;
            suspensionWheelDampingRate = wheelDampingRate;
        }

        internal void ApplyAuthoringVisualPose()
        {
            if (wheelCollider == null || wheelVisual == null)
            {
                return;
            }

            wheelVisual.localPosition = wheelCollider.center;
            wheelVisual.localRotation = Quaternion.Euler(visualRotationOffset);
        }

        // -01: the edit-time pose of the wheel visual. ApplyAuthoringVisualPose above puts the visual at the suspension
        // mount (the WheelCollider centre), but a wheel rests below its mount by the sag, travel x (1 - target
        // position): the Setup Vehicle wizard raises the mount by that sag so the wheel settles where the model shows
        // it, and OnValidate then lifted the model's wheel into the arch in the editor (0.12-0.21 m on the demo
        // vehicles) while Play Mode put it back on the ground. The editor now shows the rest pose; Awake keeps
        // ApplyAuthoringVisualPose, and SyncVisualPose owns the pose from the first frame.
        internal void ApplyAuthoringVisualRestPose()
        {
            if (wheelCollider == null || wheelVisual == null)
            {
                return;
            }

            wheelVisual.localPosition = wheelCollider.center - Vector3.up * RestSag(wheelCollider);
            wheelVisual.localRotation = Quaternion.Euler(visualRotationOffset);
        }

        // How far below its mount (the WheelCollider centre, along the wheel's local up) the wheel rests.
        internal static float RestSag(WheelCollider collider) =>
            collider == null ? 0f : collider.suspensionDistance * (1f - Mathf.Clamp01(collider.suspensionSpring.targetPosition));

        public bool TryGetGroundHit(out WheelHit hit)
        {
            if (wheelCollider != null && wheelCollider.GetGroundHit(out hit))
            {
                return true;
            }

            hit = default;
            return false;
        }

        public void ApplyAuthoringToCollider()
        {
            if (wheelCollider == null)
            {
                return;
            }

            wheelCollider.radius = radius;
            wheelCollider.mass = wheelMass;
            wheelCollider.suspensionDistance = suspensionDistance;

            var spring = wheelCollider.suspensionSpring;
            spring.spring = suspensionSpring;
            spring.damper = suspensionDamper;
            spring.targetPosition = suspensionTargetPosition;
            wheelCollider.suspensionSpring = spring;

            // First-class tip-over levers. Defaults (0 / 0.25) match WheelCollider's own built-in defaults, so this
            // write is a no-op until authored.
            wheelCollider.forceAppPointDistance = suspensionForceAppPointDistance;
            wheelCollider.wheelDampingRate = suspensionWheelDampingRate;

            RecomposeForwardGrip();

            // Route the lateral stiffness through the composer instead of writing the authored value straight in.
            // Writing it directly is exactly the second writer the composer exists to prevent — it would silently
            // discard an active AI grip multiplier or an in-progress drift whenever the chassis is re-set up or
            // OnValidate fires in the editor.
            RecomposeGrip();
        }

        internal void ApplyAIGripMultiplier(float multiplier)
        {
            _aiGripMultiplier = multiplier;
            RecomposeGrip();
        }

        /// <summary>
        /// AI-only forward/longitudinal grip authority. Composed the same way as
        /// <see cref="ApplyAIGripMultiplier"/> — clamped to only raise — but written to
        /// <see cref="WheelCollider.forwardFriction"/> instead of sideways, since the torque probe found the
        /// drive-torque bottleneck was forward tyre stiffness (slip saturation), not motor authority reaching the
        /// wheel.
        /// </summary>
        internal void ApplyAILongitudinalGripMultiplier(float multiplier)
        {
            _aiLongitudinalGripMultiplier = multiplier;
            RecomposeForwardGrip();
        }

        /// <summary>
        /// The surface path of the combined grip application. Stores the per-wheel surface multipliers and recomposes
        /// both axes together with the AI and authoring inputs, so authoring x AI x surface has exactly one writer per
        /// axis. The lateral multiplier is allowed below 1; <see cref="ApplyAIGripMultiplier"/> is preserved as the
        /// AI-only path and is never used for surface values.
        /// </summary>
        public void ApplySurfaceGrip(float forwardMultiplier, float lateralMultiplier)
        {
            float forward = Mathf.Max(0f, forwardMultiplier);
            float lateral = Mathf.Max(0f, lateralMultiplier);

            if (forward == _surfaceForwardGripMultiplier && lateral == _surfaceLateralGripMultiplier)
            {
                return;
            }

            _surfaceForwardGripMultiplier = forward;
            _surfaceLateralGripMultiplier = lateral;
            RecomposeForwardGrip();
            RecomposeGrip();
        }

        public float SurfaceForwardGripMultiplier => _surfaceForwardGripMultiplier;
        public float SurfaceLateralGripMultiplier => _surfaceLateralGripMultiplier;

        // The lateral curve shape of the surface under the wheel (SurfaceGripComposer.ShapeForSurface); (1, 1) = the
        // authored curve, the value every wheel has without a PRO surface response.
        private float _surfaceSlipScale = 1f;
        private float _surfaceFalloffScale = 1f;

        /// <summary>
        /// Reshapes the lateral curve for the surface under the wheel: the slip of the grip peak times
        /// <paramref name="slipScale"/>, the drop after it times <paramref name="falloffScale"/>. (1, 1) = the authored
        /// curve.
        /// </summary>
        public void ApplySurfaceCurve(float slipScale, float falloffScale)
        {
            if (slipScale == _surfaceSlipScale && falloffScale == _surfaceFalloffScale) return;
            _surfaceSlipScale = slipScale;
            _surfaceFalloffScale = falloffScale;
            RecomposeGrip();
        }

        public float SurfaceSlipScale => _surfaceSlipScale;
        public float SurfaceFalloffScale => _surfaceFalloffScale;

        // Drift/handbrake path. Only lowers lateral grip (Clamp01), rear-axle only — front wheels keep driftMultiplier
        // = 1 so the driver can counter-steer. The stiffness-only entry point; routes through
        // ApplyDrift.
        internal void ApplyDriftGripMultiplier(float driftMultiplier)
        {
            _driftGripMultiplier = driftMultiplier;
            RecomposeGrip();
        }

        /// <summary>
        /// Drift entry point that reshapes the lateral curve instead of only scaling it. <paramref name="driftAmount"/>
        /// is 0 when gripping and 1 at full drift; the blend carries the breakaway targets from the vehicle's
        /// <see cref="VehicleDriftProfile"/>.
        /// </summary>
        internal void ApplyDrift(float driftAmount, VehicleDriftBlend blend)
        {
            _driftAmount = driftAmount;
            _driftBlend = blend;
            _driftGripMultiplier = 1f;
            RecomposeGrip();
        }

        private void RecomposeGrip()
        {
            if (wheelCollider == null) return;
            // The composer's lowering slot now carries the true surface multiplier composed with the stiffness-only
            // stiffness-only drift multiplier — both are Clamp01 lowering factors with identical semantics, so their
            // product is the single value the composer expects. ApplyDrift zeroes the stiffness-only factor so the two drift
            // paths never stack; the surface factor is independent of both. The authored curve reshaped by the surface
            // first.
            wheelCollider.sidewaysFriction = SurfaceGripComposer.ComposeSideways(
                SurfaceGripComposer.ShapeForSurface(AuthoredSidewaysFriction(), _surfaceSlipScale, _surfaceFalloffScale),
                _aiGripMultiplier,
                surfaceMultiplier: _surfaceLateralGripMultiplier * _driftGripMultiplier,
                _driftAmount, _driftBlend);
        }

        // The authored baseline is rebuilt from the serialized fields rather than read back from
        // the collider: reading back would compound the previous frame's drift into the next one.
        private WheelFrictionCurve AuthoredSidewaysFriction() => new()
        {
            extremumSlip = sidewaysExtremumSlip,
            extremumValue = sidewaysExtremumValue,
            asymptoteSlip = sidewaysAsymptoteSlip,
            asymptoteValue = sidewaysAsymptoteValue,
            stiffness = sidewaysFrictionStiffness
        };

        // The AI-only longitudinal multiplier (raise-only) composes with the authored stiffness. adds the
        // surface forward multiplier in the surface slot (may lower below 1). Drift has no longitudinal path. Reuses
        // SurfaceGripComposer so the combine rule stays identical to the lateral path instead of a second ad hoc
        // formula.
        private void RecomposeForwardGrip()
        {
            if (wheelCollider == null) return;
            var forwardFriction = wheelCollider.forwardFriction;
            forwardFriction.stiffness = SurfaceGripComposer.Compose(
                forwardFrictionStiffness, _aiLongitudinalGripMultiplier,
                surfaceMultiplier: _surfaceForwardGripMultiplier, driftMultiplier: 1f);
            wheelCollider.forwardFriction = forwardFriction;
        }

        private void EnsureReferences()
        {
            wheelCollider ??= GetComponent<WheelCollider>();

            if (wheelVisual == null)
            {
                var fallbackVisual = transform.Find("Visual");

                if (fallbackVisual != null)
                {
                    wheelVisual = fallbackVisual;
                }
            }
        }

#if UNITY_EDITOR
        // Auto-wiring when the component is added (or Reset from its menu): the WheelCollider on this GameObject and a
        // child named "Visual" as the wheel visual, as OnValidate resolves them.
        private void Reset()
        {
            wheelCollider = null;
            wheelVisual = null;
            EnsureReferences();
        }

        private void OnValidate()
        {
            EnsureReferences();

            radius = Mathf.Max(0.01f, radius);
            wheelMass = Mathf.Max(0.01f, wheelMass);
            suspensionDistance = Mathf.Max(0f, suspensionDistance);
            suspensionSpring = Mathf.Max(0f, suspensionSpring);
            suspensionDamper = Mathf.Max(0f, suspensionDamper);
            suspensionTargetPosition = Mathf.Clamp01(suspensionTargetPosition);
            suspensionForceAppPointDistance = Mathf.Max(0f, suspensionForceAppPointDistance);
            suspensionWheelDampingRate = Mathf.Max(0f, suspensionWheelDampingRate);
            forwardFrictionStiffness = Mathf.Max(0.01f, forwardFrictionStiffness);
            sidewaysFrictionStiffness = Mathf.Max(0.01f, sidewaysFrictionStiffness);
            sidewaysExtremumSlip = Mathf.Max(0.01f, sidewaysExtremumSlip);
            sidewaysExtremumValue = Mathf.Max(0.01f, sidewaysExtremumValue);
            // Same degenerate-curve guard as VehicleDriftProfile: an asymptote at or before the extremum leaves the
            // tyre with no sliding region at all. The guard was sidewaysAsymptoteSlip = Mathf.Max(sidewaysExtremumSlip
            // + 0.01f, sidewaysAsymptoteSlip); which rewrote the author's value without a word. The Inspector now
            // reports the degenerate curve (rule VEH014, Error) and its Fix applies this same correction; only the
            // single-field bound stays here.
            sidewaysAsymptoteSlip = Mathf.Max(0.02f, sidewaysAsymptoteSlip);
            sidewaysAsymptoteValue = Mathf.Max(0f, sidewaysAsymptoteValue);

            ApplyAuthoringToCollider();
            // -01: was ApplyAuthoringVisualPose (visual at the mount); the editor shows the rest pose now.
            ApplyAuthoringVisualRestPose();
        }
#endif
    }
}
