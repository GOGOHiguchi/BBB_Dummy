using System;
using System.Collections.Generic;
using UnityEngine;

namespace LaFinca.Vehicles
{
    // Connects VehicleDefinition, VehicleRuntimeState, and IVehicleMotor to the scene. Relocated, in the same step, to
    // VehicleHealth (Combat), which already had the equivalent: * Damaged / Destroyed / NotifyDamageResult ->
    // VehicleHealth.DamageApplied / Destroyed; * IsAlive -> VehicleHealth.IsAlive (CanDrive is the Core's operational
    // flag); * ITargetable -> VehicleHealth, the one component per vehicle root that is combat-only (targetPoint was
    // authored null everywhere, V-14). The hub now references no Combat or game-foundation type.
    [AddComponentMenu("Midgard Drive/Midgard Drive Vehicle")]
    [HelpURL(VehicleDocumentationLinks.MidgardDriveVehicle)]
    [DisallowMultipleComponent]
    public sealed class MidgardDriveVehicle : MonoBehaviour
    {
        [Header("Definition")]
        [SerializeField]
        private VehicleDefinition definition;

        [Header("References")]
        [SerializeField, Tooltip("Root transform for visual elements.")]
        private Transform visualRoot;

        [Header("Attachments")]
        [SerializeField]
        private List<VehicleMountPoint> mounts = new();

        private const float SpeedChangeThreshold = 0.01f;

        private VehicleRuntimeState runtimeState;
        private IVehicleMotor motor;
        private bool hasMotorSnapshot;

        public VehicleDefinition Definition => definition;
        public VehicleRuntimeState RuntimeState => runtimeState;
        public Transform VisualRoot => visualRoot != null ? visualRoot : transform;
        public IReadOnlyList<VehicleMountPoint> Mounts => mounts;

        /// <summary>
        /// The vehicle's generic mount points (named sockets). Same list as <see cref="Mounts"/>; add-ons resolve them
        /// by id with <see cref="TryGetMountPoint"/>.
        /// </summary>
        public IReadOnlyList<VehicleMountPoint> MountPoints => mounts;

        public float MaxSpeed => definition != null ? definition.MaxSpeed : 0f;

        public event Action Initialized;
        public event Action<VehicleSpeedChangedEvent> SpeedChanged;
        public event Action<VehicleGroundingChangedEvent> Grounded;
        public event Action<VehicleGroundingChangedEvent> Airborne;
        public event Action<VehicleGroundingChangedEvent> Landed;
        public event Action<VehicleImpactEvent> ImpactDetected;
        public event Action<VehicleContactEvent> ContactChanged;
        // Drift state events. Fire when the handbrake engages/disengages the rear-axle lateral grip reduction. Follows
        // the pattern of "events published, no subscriber yet" — GameFeel is the intended consumer.
        public event Action DriftStarted;
        public event Action DriftEnded;
        // Fires when the motor's effective (dominant) surface profile changes. The payload is the neutral id + scalars
        // contract — never the surface asset.
        public event Action<VehicleSurfaceProfileChangedEvent> SurfaceProfileChanged;

        // Drive authority. The only operational flag of the Core: owners lock driving (match rules, pause, a
        // destroyed-vehicle addon) without disabling motor or input components.
        public event Action<bool> DriveAuthorityChanged;

        private bool _driftActive;
        private string _lastSurfaceProfileId;
        private readonly List<UnityEngine.Object> _driveLockOwners = new();
        private Rigidbody _body;

        // Clamp tolerance of ApplyExternalImpulse: an impulse built as Δv·m that is exactly at its ceiling must not
        // flip to "clamped" because the Δv·m/m round trip gained one ulp.
        private const float ExternalImpulseClampTolerance = 1e-4f;

        /// <summary>
        /// The mass the simulation uses — the Rigidbody's when there is one (the motor writes Definition.Mass into it
        /// on Awake), else Definition.Mass.
        /// </summary>
        public float Mass
        {
            get
            {
                Rigidbody body = ResolveBody();
                if (body != null) return body.mass;
                return definition != null ? definition.Mass : 0f;
            }
        }

        /// <summary>The chassis Rigidbody velocity (zero without a body).</summary>
        public Vector3 Velocity
        {
            get
            {
                Rigidbody body = ResolveBody();
                if (body == null) return Vector3.zero;
#if UNITY_6000_0_OR_NEWER
                return body.linearVelocity;
#else
                return body.GetLinearVelocity();
#endif
            }
        }

        /// <summary>
        /// True while this component is enabled and active and no live owner holds a drive lock. A destroyed owner
        /// (Unity null) is discarded on the next evaluation.
        /// </summary>
        public bool CanDrive => enabled && gameObject.activeInHierarchy && !HasLiveDriveLock();

        private void Awake()
        {
            if (definition == null)
            {
                Debug.LogError(
                    $"{nameof(MidgardDriveVehicle)}: VehicleDefinition is not assigned.",
                    this
                );
                enabled = false;
                return;
            }

            runtimeState = new VehicleRuntimeState(definition);
            motor = GetComponent<IVehicleMotor>();

            if (motor == null && definition.ShowDebug)
            {
                Debug.LogWarning(
                    $"{nameof(MidgardDriveVehicle)}: No IVehicleMotor found on {name}. A motor is required to drive.",
                    this
                );
            }
        }

        private void Start()
        {
            Initialized?.Invoke();
        }

        private void FixedUpdate()
        {
            RefreshMotorSnapshot();
        }

        private void OnCollisionEnter(Collision collision)
        {
            // The Enter contact is built once, by value, and travels on both events, so ImpactDetected subscribers keep
            // their invocation order without reading the reused Collision.
            VehicleContactEvent contact = collision != null
                ? BuildContactEvent(collision, VehicleContactPhase.Enter)
                : default;
            ImpactDetected?.Invoke(new VehicleImpactEvent(this, collision, collision.relativeVelocity.magnitude, contact));
            PublishContact(collision, VehicleContactPhase.Enter);
        }

        private void OnCollisionStay(Collision collision)
        {
            PublishContact(collision, VehicleContactPhase.Stay);
        }

        private void OnCollisionExit(Collision collision)
        {
            PublishContact(collision, VehicleContactPhase.Exit);
        }

        private void PublishContact(Collision collision, VehicleContactPhase phase)
        {
            if (collision == null) return;
            ContactChanged?.Invoke(BuildContactEvent(collision, phase));
        }

        // The physical facts of a contact, read once inside the callback. Counterpart, collider, normal, point,
        // relative velocity and phase are what PublishContact sent before; the remaining facts are the ones the impact
        // controller read from the Collision (same formulas).
        private VehicleContactEvent BuildContactEvent(Collision collision, VehicleContactPhase phase)
        {
            bool hasContactPoint = collision.contactCount > 0;
            ContactPoint contact = hasContactPoint ? collision.GetContact(0) : default;
            MidgardDriveVehicle counterpart = collision.collider != null
                ? collision.collider.GetComponentInParent<MidgardDriveVehicle>()
                : null;
            Vector3 relativeVelocity = collision.relativeVelocity;
            Vector3 impactDirection = relativeVelocity.sqrMagnitude > 0.001f
                ? relativeVelocity.normalized
                : transform.forward;
            float forwardAlignment = Mathf.Clamp01(Vector3.Dot(transform.forward, impactDirection));
            Rigidbody otherBody = collision.rigidbody;
            return new VehicleContactEvent(
                this, counterpart != this ? counterpart : null, collision.collider,
                contact.normal, contact.point, relativeVelocity, phase,
                otherBody, collision.impulse, hasContactPoint,
                otherBody == null || otherBody.isKinematic, forwardAlignment);
        }

        public void ApplyMotorInput(VehicleMotorInput input)
        {
            // While an owner holds a drive lock the command is dropped and the motor only sees its own zeroed buffer.
            // With no lock (every path today) nothing changes.
            if (_driveLockOwners.Count > 0 && HasLiveDriveLock()) return;

            motor?.ApplyInput(input);

            // Drift edge detection — fire when the handbrake engages the rear-axle lateral grip reduction. A small
            // threshold avoids chatter; any nonzero handbrake counts as "drifting" for the event.
            SetDriftActive(input.Handbrake > 0.01f);
        }

        // Single edge detector for the drift events, so every path that ends a drift (input release, StopMotor,
        // disable) closes the event pair. A DriftStarted with no matching DriftEnded would leave a future GameFeel
        // subscriber stuck in a drift state.
        private void SetDriftActive(bool drifting)
        {
            if (drifting == _driftActive) return;
            _driftActive = drifting;
            if (drifting) DriftStarted?.Invoke();
            else DriftEnded?.Invoke();
        }

        // Aggregated wheel sideways/forward slip from the motor's wheels. Returns max abs sideways slip across grounded
        // wheels (0 when no wheel is grounded). GameFeel is the intended consumer; never read by gameplay rules.
        public float GetAggregatedWheelSlip()
        {
            // Capability instead of the WheelColliderVehicleMotor cast. The snapshot's MaxAbsSidewaysSlip is the same
            // max-abs fold over grounded wheels as GetMaxSidewaysSlip.
            if (motor is IVehicleWheelSlipSource slipSource)
            {
                return slipSource.GetAggregatedSlipSnapshot().MaxAbsSidewaysSlip;
            }
            return 0f;
        }

        // Blended longitudinal grip authority of the surface under the wheels (1 = asphalt, ice ~0.25). Scalar only —
        // the AI stopping seam consumes this instead of any surface asset, so bots stop estimating asphalt braking
        // distances on ice.
        public float GetSurfaceBrakingAuthority()
        {
            if (motor is IVehicleSurfaceSource surfaceSource)
            {
                return surfaceSource.CurrentSurfaceBrakingAuthority;
            }
            return 1f;
        }

        // Forward + sideways slip snapshot, alongside GetAggregatedWheelSlip (signature and semantics preserved, ).
        public AggregatedWheelSlip GetAggregatedSlipSnapshot()
        {
            if (motor is IVehicleWheelSlipSource slipSource)
            {
                return slipSource.GetAggregatedSlipSnapshot();
            }
            return AggregatedWheelSlip.Empty;
        }

        /// <summary>
        /// Tells the caller whether the motor offers an optional capability (IVehicleWheelSlipSource,
        /// IVehicleSurfaceSource, IVehicleExternalMotionYield, IVehicleSelfRighting, IVehicleHandlingAssist,
        /// IVehicleStoppingEstimator, IVehicleTeleportReset). False without a motor.
        /// </summary>
        public bool TryGetMotorCapability<T>(out T capability) where T : class
        {
            capability = motor as T;
            return capability != null;
        }

        /// <summary>
        /// Neutral replacement of ConfigureAIHandling. Returns false when the motor has no IVehicleHandlingAssist
        /// (explicit degradation instead of a silent no-op).
        /// </summary>
        public bool TryApplyHandlingAssist(VehicleHandlingAssist assist)
        {
            if (motor is IVehicleHandlingAssist handlingAssist)
            {
                handlingAssist.SetHandlingAssist(assist);
                return true;
            }

            return false;
        }

        /// <summary>Neutral replacement of ClearAIHandling.</summary>
        public void ClearHandlingAssist()
        {
            if (motor is IVehicleHandlingAssist handlingAssist) handlingAssist.ClearHandlingAssist();
        }

        /// <summary>
        /// Neutral replacement of EstimateStopping(AIStoppingContext). Without an IVehicleStoppingEstimator the hub
        /// answers with the same kinematic fallback numbers it used before, reported as <c>"fallback_no_estimator"</c>.
        /// </summary>
        public VehicleStoppingEstimate EstimateStopping(VehicleStoppingQuery query)
        {
            if (motor is IVehicleStoppingEstimator estimator)
                return estimator.EstimateStopping(query);

            float speed = query.SpeedMetersPerSecond;
            float braking = definition != null ? Mathf.Max(0.1f, definition.Braking) : 1f;
            float kinematic = speed * query.ReactionSeconds + speed * speed / (2f * braking);
            float authority = query.IsGrounded
                ? Mathf.Max(0.25f, query.BrakingAuthority)
                : 0.12f;
            float confidence = query.IsGrounded ? 0.65f : 0.2f;
            return new VehicleStoppingEstimate(kinematic / authority, authority, confidence, "fallback_no_estimator");
        }

        /// <summary>
        /// Applies a bounded external impulse to the chassis body. Validates the request, converts with the body's
        /// mass, clamps |Δv| to <see cref="VehicleExternalImpulse.MaxVelocityChange"/>, applies it (at the point when
        /// one is given) and, when <see cref="VehicleExternalImpulse.MotorYieldSeconds"/> is positive, asks the motor's
        /// IVehicleExternalMotionYield not to cancel the motion. A motor without that capability still gets the
        /// impulse; the result says <c>MotorYielded = false</c>.
        /// </summary>
        public VehicleExternalImpulseResult ApplyExternalImpulse(in VehicleExternalImpulse request)
        {
            if (!request.IsValid)
                return VehicleExternalImpulseResult.Rejected(VehicleExternalImpulseStatus.RejectedInvalidRequest);
            if (!enabled || !gameObject.activeInHierarchy)
                return VehicleExternalImpulseResult.Rejected(VehicleExternalImpulseStatus.RejectedInactive);

            Rigidbody body = ResolveBody();
            if (body == null)
                return VehicleExternalImpulseResult.Rejected(VehicleExternalImpulseStatus.RejectedNoBody);
            if (body.isKinematic)
                return VehicleExternalImpulseResult.Rejected(VehicleExternalImpulseStatus.RejectedKinematicBody);

            float mass = body.mass;
            Vector3 appliedImpulse = request.Impulse;
            Vector3 velocityChange = appliedImpulse / mass;
            float ceiling = request.MaxVelocityChange;
            var status = VehicleExternalImpulseStatus.Applied;
            if (velocityChange.sqrMagnitude > ceiling * ceiling * (1f + ExternalImpulseClampTolerance))
            {
                velocityChange = velocityChange.normalized * ceiling;
                appliedImpulse = velocityChange * mass;
                status = VehicleExternalImpulseStatus.AppliedClamped;
            }

            if (request.HasPoint)
                body.AddForceAtPosition(appliedImpulse, request.Point, ForceMode.Impulse);
            else
                body.AddForce(appliedImpulse, ForceMode.Impulse);

            bool yielded = false;
            if (request.MotorYieldSeconds > 0f)
            {
                IVehicleMotor resolvedMotor = motor ?? GetComponent<IVehicleMotor>();
                if (resolvedMotor is IVehicleExternalMotionYield motionYield)
                {
                    motionYield.YieldToExternalMotion(request.MotorYieldSeconds);
                    yielded = true;
                }
            }

            return new VehicleExternalImpulseResult(status, appliedImpulse, velocityChange, yielded);
        }

        /// <summary>
        /// An owner locks driving. Locks compose per owner (releasing a pause does not re-enable a destroyed vehicle).
        /// The first lock stops the motor once, which also closes the drift event pair; motor and input components stay
        /// enabled.
        /// </summary>
        public void AcquireDriveLock(UnityEngine.Object owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));

            bool couldDrive = CanDrive;
            if (_driveLockOwners.Contains(owner)) return;

            bool firstLock = !HasLiveDriveLock();
            _driveLockOwners.Add(owner);
            if (firstLock) StopMotor();
            RaiseDriveAuthorityIfChanged(couldDrive);
        }

        /// <summary>Releases this owner's drive lock (no-op when it holds none).</summary>
        public void ReleaseDriveLock(UnityEngine.Object owner)
        {
            if (owner == null) return;

            bool couldDrive = CanDrive;
            if (!_driveLockOwners.Remove(owner)) return;
            RaiseDriveAuthorityIfChanged(couldDrive);
        }

        /// <summary>Whether this owner currently holds a drive lock.</summary>
        public bool IsDriveLockedBy(UnityEngine.Object owner) => owner != null && _driveLockOwners.Contains(owner);

        private bool HasLiveDriveLock()
        {
            if (_driveLockOwners.Count == 0) return false;
            _driveLockOwners.RemoveAll(owner => owner == null);
            return _driveLockOwners.Count > 0;
        }

        private void RaiseDriveAuthorityIfChanged(bool couldDrive)
        {
            bool canDrive = CanDrive;
            if (canDrive != couldDrive) DriveAuthorityChanged?.Invoke(canDrive);
        }

        private Rigidbody ResolveBody()
        {
            if (_body == null) _body = GetComponent<Rigidbody>();
            return _body;
        }

        public void StopMotor()
        {
            motor?.Stop();
            // The motor restores rear grip on Stop, so the drift is over — close the event pair here too instead of
            // waiting for an ApplyMotorInput that may never come (StopMotor is called from
            // VehicleInputReader.OnDisable).
            SetDriftActive(false);
        }

        /// <summary>
        /// Repositions the complete vehicle through the physics owner and clears motion carried
        /// from the abandoned pose. Recovery teleports must not leave a downward velocity capable
        /// of advancing the body through the destination floor on the next fixed step.
        /// </summary>
        public void TeleportToPose(Vector3 position, Quaternion rotation)
        {
            StopMotor();

            Rigidbody body = GetComponent<Rigidbody>();
            if (body != null)
            {
                body.position = position;
                body.rotation = rotation;
                body.SetLinearVelocity(Vector3.zero);
                body.angularVelocity = Vector3.zero;
            }
            else
            {
                transform.SetPositionAndRotation(position, rotation);
                body = GetComponentInChildren<Rigidbody>();
                if (body != null)
                {
                    body.SetLinearVelocity(Vector3.zero);
                    body.angularVelocity = Vector3.zero;
                }
            }

            if (motor is IVehicleTeleportReset teleportReset) teleportReset.ResetAfterTeleport();
            runtimeState?.SetCurrentSpeed(0f);
            Physics.SyncTransforms();
        }
        // Same lookup by id: TryGetMountPoint(string) below, or the kit's
        // VehicleMountTypeMountIds.TryGetMountPoint(chassis, VehicleMountType) for the combat taxonomy.

        /// <summary>
        /// The first mount point whose <see cref="VehicleMountPoint.MountId"/> equals <paramref name="mountId"/>
        /// (ordinal), in list order, which is the order the removed TryGetMount(VehicleMountType) used.
        /// </summary>
        public bool TryGetMountPoint(string mountId, out VehicleMountPoint mountPoint)
        {
            if (mounts != null && !string.IsNullOrEmpty(mountId))
            {
                for (var index = 0; index < mounts.Count; index++)
                {
                    mountPoint = mounts[index];

                    if (mountPoint != null && string.Equals(mountPoint.MountId, mountId, System.StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            mountPoint = null;
            return false;
        }

        public void RefreshMotorSnapshot()
        {
            if (motor == null || runtimeState == null)
            {
                return;
            }

            var previousSpeed = runtimeState.CurrentSpeed;
            var previousGrounded = runtimeState.IsGrounded;
            var currentSpeed = motor.CurrentSpeed;
            var isGrounded = motor.IsGrounded;

            runtimeState.SetCurrentSpeed(currentSpeed);
            runtimeState.SetGrounded(isGrounded);

            if (!hasMotorSnapshot)
            {
                hasMotorSnapshot = true;
                return;
            }

            if (Mathf.Abs(previousSpeed - runtimeState.CurrentSpeed) > SpeedChangeThreshold)
            {
                SpeedChanged?.Invoke(new VehicleSpeedChangedEvent(this, previousSpeed, runtimeState.CurrentSpeed));
            }

            PublishSurfaceProfileChangeIfChanged();

            if (previousGrounded == runtimeState.IsGrounded)
            {
                return;
            }

            var groundingEvent = new VehicleGroundingChangedEvent(this, previousGrounded, runtimeState.IsGrounded);

            if (runtimeState.IsGrounded)
            {
                Grounded?.Invoke(groundingEvent);
                Landed?.Invoke(groundingEvent);
                return;
            }

            Airborne?.Invoke(groundingEvent);
        }

        // Edge detector for the neutral surface-change event. The motor owns detection (it resolves the dominant
        // profile each tick); MidgardDriveVehicle only publishes the transition, mirroring the speed/grounding pattern. The
        // payload is built from the snapshot's id + scalars — no asset, collider or UnityEngine.Object crosses the
        // event.
        private void PublishSurfaceProfileChangeIfChanged()
        {
            // Capability instead of the concrete cast; without it the event never fires.
            if (!(motor is IVehicleSurfaceSource surfaceSource))
            {
                return;
            }

            var snapshot = surfaceSource.CurrentSurfaceProfileSnapshot;

            if (snapshot.ProfileId == _lastSurfaceProfileId)
            {
                return;
            }

            _lastSurfaceProfileId = snapshot.ProfileId;
            SurfaceProfileChanged?.Invoke(new VehicleSurfaceProfileChangedEvent(this, snapshot));
        }
    }
}
