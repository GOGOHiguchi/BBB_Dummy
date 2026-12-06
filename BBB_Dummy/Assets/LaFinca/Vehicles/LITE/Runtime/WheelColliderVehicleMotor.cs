using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using UnityEngine;
#if UNITY_6000_0_OR_NEWER
using CompatPhysicsMaterial = UnityEngine.PhysicsMaterial;
using CompatPhysicsMaterialCombine = UnityEngine.PhysicsMaterialCombine;
#else
using CompatPhysicsMaterial = UnityEngine.PhysicMaterial;
using CompatPhysicsMaterialCombine = UnityEngine.PhysicMaterialCombine;
#endif

// The alias above names the chassis material type of either Unity line (PhysicMaterial before Unity 6, PhysicsMaterial
// since); Rigidbody velocity and damping go through UnityPhysicsCompat.
namespace LaFinca.Vehicles
{
    // Designer-facing per-axle suspension authoring in ride frequency (Hz) and damping ratio (zeta) instead of raw N/m
    // -- SuspensionMath derives spring/damper, invariant to VehicleDefinition.Mass. travelDistance/targetPosition move
    // here too since they are part of the same authored ride, not per-wheel accidents.
    [Serializable]
    public struct AxleSuspensionProfile
    {
        [Min(0.01f)]
        public float frequencyHz;

        [Min(0f)]
        public float dampingRatio;

        [Min(0.01f)]
        public float travelDistance;

        [Range(0f, 1f)]
        public float targetPosition;

        // First-class tip-over lever independent of centerOfMass and antiRollStiffness. 0 = WheelCollider's own default
        // (force applied at the wheel's own point).
        [Tooltip("Distance below the wheel center the suspension force is applied, in meters. 0 = the WheelCollider default.")]
        public float forceAppPointDistance;

        // WheelCollider's own built-in default is 0.25 when never set (verified 2026-08-31); authoring this field at
        // 0.25 is therefore a no-op relative to pre- behaviour.
        [Min(0f)]
        public float wheelDampingRate;

        // Renamed in the source before the v1.0 API freeze.
        public static AxleSuspensionProfile Default => new()
        {
            frequencyHz = 1.2f,
            dampingRatio = 0.45f,
            travelDistance = 0.34f,
            targetPosition = 0.24f,
            forceAppPointDistance = 0f,
            wheelDampingRate = 0.25f,
        };
    }

    [AddComponentMenu("Midgard Drive/Wheel Collider Vehicle Motor")]
    [HelpURL(VehicleDocumentationLinks.WheelColliderVehicleMotor)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(MidgardDriveVehicle))]
    // The AI-named contracts (IAIVehicleHandlingTunable, IAIContextualStoppingDistanceProvider) left the Core; their
    // neutral successors IVehicleHandlingAssist and IVehicleStoppingEstimator carry the same behavior.
    public sealed class WheelColliderVehicleMotor : MonoBehaviour, IVehicleMotor,
        IVehicleTeleportReset,
        // Each one delegates to the member that already existed; no physics changes.
        IVehicleWheelSlipSource, IVehicleSurfaceSource, IVehicleExternalMotionYield, IVehicleSelfRighting,
        IVehicleHandlingAssist, IVehicleStoppingEstimator
    {
        // Above this frequency the spring becomes unstable at the default fixed timestep (0.02 s); OnValidate warns
        // instead of clamping.
        private const float MaxStableSuspensionFrequencyHz = VehiclePhysicsEnvironment.ReferenceMaxStableSuspensionFrequencyHz;
        [Header("References")]
        [SerializeField]
        private Rigidbody body;
        private float combatImpulseStopProtectionUntil;

        [SerializeField]
        private Collider chassisCollider;

        [SerializeField]
        private MidgardDriveVehicle combatVehicle;

        [SerializeField]
        private VehicleWheelBinding[] wheels = Array.Empty<VehicleWheelBinding>();

        [Header("Drive")]
        [SerializeField, Range(0.1f, 1f)]
        private float reverseSpeedFactor = 0.45f;

        [SerializeField, Min(0.1f)]
        private float motorTorqueFactor = 120f;

        [SerializeField, Min(0.1f)]
        private float brakeTorqueFactor = 44f;

        [SerializeField, Min(0f)]
        private float idleBrakeTorque = 8f;

        [SerializeField, Min(0f)]
        private float extraDownforce = 2f;

        [SerializeField, Range(0f, 1f)]
        private float traversableDownforceMultiplier = 0.65f;

        [SerializeField, Range(0f, 1f)]
        private float launchableDownforceMultiplier = 0.05f;

        [SerializeField, Min(0f)]
        private float softBlockerDownforceMultiplier = 1.2f;

        [SerializeField, Min(0f)]
        private float launchAssistMinSpeed = 8f;

        [SerializeField, Min(0f)]
        private float launchAssistVelocityBoost = 2.35f;

        [SerializeField, Min(0f)]
        private float traversableClimbAssistSpeed = 4.5f;

        [SerializeField, Min(1f)]
        private float traversableClimbTorqueMultiplier = 1.35f;

        [SerializeField, Min(0f)]
        private float launchableClimbAssistSpeed = 6f;

        [SerializeField, Min(1f)]
        private float launchableClimbTorqueMultiplier = 1.85f;

        [Header("Steering")]
        [SerializeField, Min(0f)]
        private float maxSteerAngleAtLowSpeed = 28f;

        [SerializeField, Min(0f)]
        private float maxSteerAngleAtHighSpeed = 13f;

        [SerializeField, Min(0f)]
        private float steerAngleResponse = 150f;

        // The shape of the speed-sensitive steering limit between the two angles above. Above 1 the limit falls faster
        // with speed: at 65 km/h the Sedan preset's straight limit (21°) pushed the front tyres to sideways slip 0.45,
        // past their grip peak at 0.2, so the car turned in hard and then washed out; exponent 2 with 4.5° at top speed
        // gives 10° there, at the peak.
        [SerializeField, Min(0.1f)]
        [Tooltip("Shape of the steering limit between the low-speed and top-speed angles. 1 = straight line; 2 = falls with the square of the remaining speed, keeping the front tyres near their grip peak.")]
        private float steerSpeedCurve = 1f;

        [Header("Chassis")]
        [SerializeField]
        private Vector3 centerOfMass = new(0f, 0.42f, 0f);

        [SerializeField, Range(0f, 1f)]
        private float chassisSurfaceFriction = 0.12f;

        // AngularDrag era um literal 0.5f dentro de ApplyChassisSetup — edits de Rigidbody no prefab eram
        // silenciosamente sobrescritos em runtime.
        [SerializeField, Min(0f)]
        private float angularDrag = 0.5f;

        // Each one now has a declared authority (VehicleRigidbodyAuthorityModel): mass, angularDrag and centerOfMass
        // are DERIVED from the definition and this motor, constraints are MOTOR OWNS, and drag, interpolation,
        // collision detection and the chassis material are PRODUCT DEFAULTS that a user can keep from the
        // Rigidbody/Collider with these flags. GetRigidbodyAuthority reports every row, including the values it
        // replaced.
        [SerializeField, Tooltip("Product-default Rigidbody/Collider properties the motor leaves as authored on the component. None: the motor applies its defaults (drag 0, Interpolate, ContinuousDynamic, low-friction chassis material).")]
        private VehicleRigidbodyUserAuthored userAuthoredRigidbody = VehicleRigidbodyUserAuthored.None;

        [Header("Suspension Profile")]
        [Tooltip("Enables the suspension authored by axle in ride frequency (Hz) and damping ratio, applied to the wheels at start-up. Off (default): every wheel keeps its own spring and damper.")]
        [SerializeField]
        private bool suspensionProfileEnabled;

        [SerializeField, Range(0f, 1f), Tooltip("Fraction of vehicle mass carried by the front axle; the rest goes to the rear. Axle classification reuses the anti-roll bar's own local.z convention (never a second one).")]
        private float frontAxleMassShare = 0.5f;

        [SerializeField]
        private AxleSuspensionProfile frontAxleSuspension = AxleSuspensionProfile.Default;

        [SerializeField]
        private AxleSuspensionProfile rearAxleSuspension = AxleSuspensionProfile.Default;

        [Header("Anti-Roll")]
        [Tooltip("Anti-roll bar stiffness per axle, in N/m of suspension travel difference. 0 = off. Tall, light vehicles use about 10000-16000 so they do not tip over.")]
        [SerializeField, Min(0f)]
        private float antiRollStiffness = 0f;

        // The bar's stiffness split between the axles.
        [Tooltip("Share of the anti-roll stiffness on the front axle (the rear gets the rest), times two: 0.5 = both axles at Anti-Roll Stiffness. Over 0.5 = stiffer front (understeer), under = stiffer rear (oversteer).")]
        [SerializeField, Range(0f, 1f)]
        private float antiRollFrontShare = 0.5f;

        [Header("Recovery")]
        [SerializeField, Min(0f)]
        private float recoverMaxSpeed = 2.5f;

        [SerializeField, Range(-1f, 1f)]
        private float recoverUprightDotThreshold = 0.45f;

        [SerializeField, Min(0f)]
        private float recoverLiftHeight = 1.15f;

        [SerializeField, Min(0.05f)]
        private float recoverTransitionDuration = 0.55f;

        [Header("Debug")]
        [SerializeField]
        private bool showWheelDebug;

        [Header("Handbrake / Drift")]
        [SerializeField, Range(0f, 1f)]
        [Tooltip("Lateral grip floor applied to the rear axle while the handbrake is held. 1 = no drift.")]
        private float driftGripFloor = 0.35f;

        [SerializeField, Min(0.01f)]
        [Tooltip("Time constant (s) for grip recovery when the handbrake is released. Small = snappy.")]
        private float driftGripRecoveryTau = 0.1f;

        [SerializeField, Min(0f)]
        [Tooltip("Rear-axle brake torque while the handbrake is held, as a fraction of the vehicle Braking value. Near 1 the car stops instead of rotating.")]
        private float handbrakeBrakeScale = 0.4f;

        // The front axle's share of the service brake while the handbrake is held without throttle or brake. 0 keeps
        // exactly (the front rolls free, no idle brake). Measured on the Sedan preset at 65 km/h: rear brake 0.4 alone
        // left the rear unlocked and slowed the car at 0.36 g; rear 0.8 with front 0.35 locks the rear and slows it at
        // 0.57 g, and the car still rotates when steered.
        [SerializeField, Range(0f, 1f)]
        [Tooltip("Front brake torque while the handbrake is held without throttle or brake, as a share of Braking. 0 = the front rolls free.")]
        private float handbrakeFrontBrakeShare = 0f;

        // With this on, the throttle keeps driving while the brake is held going forward, so the driver can brake with
        // the left foot to turn the car in or hold the revs on loose ground.
        [SerializeField]
        [Tooltip("Keep the throttle's drive while the brake is held going forward (left-foot braking). Off = braking cuts the throttle.")]
        private bool throttleWhileBraking;

        private VehicleMotorInput currentInput = VehicleMotorInput.Zero;
        private VehicleMotorInput bufferedInput = VehicleMotorInput.Zero;
        // Whether ApplyInput was called since the last physics step consumed the buffer, and the rendered frame of that
        // step. See ResolveStepInput.
        private bool _inputReceivedSinceStep;
        private int _lastInputStepFrame = -1;
        // Refinement: whether the last ApplyInput ran outside a physics step (a driver in Update), and whether the
        // input the previous step used came from such a driver. Only that input is held.
        private bool _lastInputSentFromRenderLoop;
        private bool _currentInputFromRenderLoop;
        // The Rigidbody/Collider values as authored, captured just before ApplyChassisSetup writes.
        private bool _chassisSetupApplied;
        private AuthoredChassisState _authoredBeforeSetup;
        private int driveWheelCount;
        private int steerWheelCount;
        private int brakeWheelCount;
        // Current drift grip on rear wheels (1 = full grip, driftGripFloor = drifting).
        private float _currentRearDriftGrip = 1f;
        // 0 = gripping, 1 = fully drifting. Used by the profile path; the motor's own rear grip reduction keeps using
        // _currentRearDriftGrip above.
        private float _currentRearDriftAmount;
        private bool _warnedMissingDefinitionForHandbrake;
        private VehicleSurfaceCategory currentSurfaceCategory;
        private VehicleSurfaceCategory lastGroundedSurfaceCategory;
        private Vector3 lastGroundedSurfaceNormal = Vector3.up;
        private bool wasGroundedLastFixedUpdate;
        private bool isRecovering;
        // Held as the neutral VehicleHandlingAssist (same seven channels, same >= 1 clamps as the removed
        // AIHandlingSettings). The private name stays: probe tests read it by reflection.
        private VehicleHandlingAssist _aiHandling = VehicleHandlingAssist.None;

        // The motor reads the result through IVehicleSurfaceResponse, and without one every value is the neutral
        // asphalt baseline the fields started at.
        private IVehicleSurfaceResponse _surfaceResponse;
        private IVehicleSuspensionStep _suspensionStep;
        // The drive extensions (PRO engine and gearbox, differential, assists, boost, cruise). Without them each step
        // runs the LITE rule exactly.
        private IVehicleDrivetrain _drivetrain;
        private IVehicleWheelTorqueModifier[] _wheelTorqueModifiers = Array.Empty<IVehicleWheelTorqueModifier>();
        private IVehicleInputModifier[] _inputModifiers = Array.Empty<IVehicleInputModifier>();
        private IVehicleSpeedLimitModifier[] _speedLimitModifiers = Array.Empty<IVehicleSpeedLimitModifier>();
        private VehicleMotorInput _resolvedInput = VehicleMotorInput.Zero;
        private bool _inputModifiedThisStep;
        private bool _stepDrivetrainActive;
        private float _stepEngineBrakeTorque;
        private float _lastDriveTorque;

        public bool IsGrounded { get; private set; }
        public float CurrentSpeed { get; private set; }
        public bool IsRecovering => isRecovering;

        // Exposes the same upright threshold BeginRecoverTransition already gates on, so a near-rollover detector can
        // watch the chassis approach it without a second, independently-authored threshold drifting out of sync with
        // when recovery actually kicks in.
        public float RecoverUprightDotThreshold => recoverUprightDotThreshold;

        // The effective (dominant) surface profile as id + scalars, and the blended longitudinal grip authority. Both
        // are neutral until a wheel contacts an authored profile. MidgardDriveVehicle mirrors them to AI stopping and the
        // neutral event — no consumer ever receives the SurfaceProfileDefinition asset itself. both come from the
        // vehicle's IVehicleSurfaceResponse (PRO) now; without one they are the neutral values they held before any
        // authored profile was touched (Neutral, 1).
        public VehicleSurfaceProfileSnapshot CurrentSurfaceProfileSnapshot
        {
            get
            {
                var response = ActiveSurfaceResponse;
                return response != null ? response.Snapshot : VehicleSurfaceProfileSnapshot.Neutral;
            }
        }

        public float CurrentSurfaceBrakingAuthority
        {
            get
            {
                var response = ActiveSurfaceResponse;
                return response != null ? response.BrakingAuthority : 1f;
            }
        }

        // ---- read-only state for the motor's extensions (VehicleMotorExtensions.cs) ----

        /// <summary>The motor's wheels, in the order its extensions index them. Never null.</summary>
        public IReadOnlyList<VehicleWheelBinding> Wheels => wheels ?? Array.Empty<VehicleWheelBinding>();

        /// <summary>The Rigidbody the motor drives.</summary>
        public Rigidbody Body => body;

        /// <summary>Whether the vehicle was grounded at the end of the previous physics step.</summary>
        public bool WasGroundedLastStep => wasGroundedLastFixedUpdate;

        /// <summary>
        /// The highest-priority surface category under the wheels, as resolved in the current physics step (during
        /// <see cref="IVehicleSuspensionStep.BeforeSurfaceStep"/> it is still the previous step's).
        /// </summary>
        public VehicleSurfaceCategory CurrentSurfaceCategory => currentSurfaceCategory;

        /// <summary>Whether the vehicle has an active grip-by-material extension (<see cref="IVehicleSurfaceResponse"/>).</summary>
        public bool HasSurfaceResponse => ActiveSurfaceResponse != null;

        /// <summary>Whether the vehicle has an active suspension extension (<see cref="IVehicleSuspensionStep"/>).</summary>
        public bool HasSuspensionStep => ActiveSuspensionStep != null;

        /// <summary>
        /// Raised by <see cref="ReapplySetup"/> after the start-up values were applied again, so an extension that derives
        /// something from them when it starts (a gearbox's final drive from the top speed) derives it again.
        /// </summary>
        public event Action SetupReapplied;

        /// <summary>
        /// Applies again what the motor sets once when it wakes up: the definition's mass, the center of mass, angular drag
        /// and chassis friction, the axle suspension profiles, and each wheel's radius, spring, damper and grip. For tuning
        /// in Play Mode (the Inspector calls it when one of those values changes); driving never needs it. The Rigidbody
        /// values recorded before the first setup stay as they were. Does nothing before the motor has woken up.
        /// </summary>
        public void ReapplySetup()
        {
            if (!_chassisSetupApplied || body == null || combatVehicle == null || combatVehicle.Definition == null) return;
            var authored = _authoredBeforeSetup;
            ApplyChassisSetup();
            _authoredBeforeSetup = authored;
            RefreshExtensions();
            SetupReapplied?.Invoke();
        }

        /// <summary>
        /// Finds the extensions on this GameObject again. The motor does it when it wakes up; call this after adding or
        /// removing an extension component at runtime. An extension that is a disabled Behaviour is ignored while disabled.
        /// </summary>
        public void RefreshExtensions()
        {
            _surfaceResponse = GetComponent<IVehicleSurfaceResponse>();
            _suspensionStep = GetComponent<IVehicleSuspensionStep>();
            // The drive extensions; the per-step lists keep their Order (stable for ties).
            _drivetrain = GetComponent<IVehicleDrivetrain>();
            _wheelTorqueModifiers = GetComponents<IVehicleWheelTorqueModifier>().Select((m, i) => (m, i))
                .OrderBy(e => e.m.Order).ThenBy(e => e.i).Select(e => e.m).ToArray();
            _inputModifiers = GetComponents<IVehicleInputModifier>().Select((m, i) => (m, i))
                .OrderBy(e => e.m.Order).ThenBy(e => e.i).Select(e => e.m).ToArray();
            _speedLimitModifiers = GetComponents<IVehicleSpeedLimitModifier>();
        }

        /// <summary>Whether the vehicle has an active drivetrain extension (<see cref="IVehicleDrivetrain"/>).</summary>
        public bool HasDrivetrain => ActiveDrivetrain != null;

        /// <summary>The driver's command in the current physics step, before any <see cref="IVehicleInputModifier"/>.</summary>
        public VehicleMotorInput ResolvedInput => _inputModifiedThisStep ? _resolvedInput : currentInput;

        /// <summary>The command the motor applies in the current physics step, after the input modifiers.</summary>
        public VehicleMotorInput AppliedInput => currentInput;

        /// <summary>Speed along the vehicle's forward axis, in m/s (negative when rolling back).</summary>
        public float ForwardSpeed => GetForwardSpeed();

        /// <summary>Total drive torque sent to the driven wheels in the last physics step, in N·m (signed).</summary>
        public float LastDriveTorque => _lastDriveTorque;

        /// <summary>The LITE rule's full-throttle total drive torque, in N·m (definition Acceleration x Motor Torque Factor).</summary>
        public float PeakDriveTorque =>
            combatVehicle != null && combatVehicle.Definition != null ? combatVehicle.Definition.Acceleration * motorTorqueFactor : 0f;

        /// <summary>Product of the active <see cref="IVehicleSpeedLimitModifier"/> multipliers (1 without any).</summary>
        public float SpeedLimitMultiplier
        {
            get
            {
                float multiplier = 1f;
                foreach (var modifier in _speedLimitModifiers)
                    if (IsActive(modifier)) multiplier *= Mathf.Max(0f, modifier.MaxSpeedMultiplier);
                return multiplier;
            }
        }

        private IVehicleDrivetrain ActiveDrivetrain => IsActive(_drivetrain) ? _drivetrain : null;

        private IVehicleSurfaceResponse ActiveSurfaceResponse => IsActive(_surfaceResponse) ? _surfaceResponse : null;

        private IVehicleSuspensionStep ActiveSuspensionStep => IsActive(_suspensionStep) ? _suspensionStep : null;

        // Unity-null aware: a destroyed extension component is gone, a disabled one is off.
        private static bool IsActive(object extension) => extension switch
        {
            null => false,
            Behaviour behaviour => behaviour != null && behaviour.enabled,
            UnityEngine.Object unityObject => unityObject != null,
            _ => true,
        };

        private float SurfaceMaxSpeedMultiplier
        {
            get
            {
                var response = ActiveSurfaceResponse;
                return response != null ? response.MaxSpeedMultiplier : 1f;
            }
        }

        private float SurfaceDownforceMultiplier
        {
            get
            {
                var response = ActiveSurfaceResponse;
                return response != null ? response.DownforceMultiplier : 1f;
            }
        }

        // The per-vehicle climb-capability authority (distinct from the shared-geometry wall boundary in
        // LaFinca.Vehicles.SlopeThresholdDefinition). Computed, not eyeballed, from this vehicle's own
        // mass/torque/wheel setup via ClimbCapabilityMath -- available torque uses definition.Acceleration *
        // motorTorqueFactor at full throttle with no climb-assist multiplier, since this expresses the vehicle's
        // inherent capability the assist multiplier is layered on top of, not the assisted result.
        public float GetMaxClimbAngleDegrees()
        {
            if (combatVehicle == null || combatVehicle.Definition == null || wheels == null)
                return 0f;

            var radiusSum = 0f;
            var frictionSum = 0f;
            var driveWheels = 0;
            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];
                if (wheel == null || !wheel.CanDrive || wheel.WheelCollider == null) continue;
                radiusSum += wheel.WheelCollider.radius;
                frictionSum += wheel.WheelCollider.forwardFriction.stiffness;
                driveWheels++;
            }
            if (driveWheels == 0) return 0f;

            var availableTorque = combatVehicle.Definition.Acceleration * motorTorqueFactor;
            var averageRadius = radiusSum / driveWheels;
            var averageFriction = frictionSum / driveWheels;
            return ClimbCapabilityMath.MaxClimbAngleDegrees(
                availableTorque, combatVehicle.Definition.Mass, averageRadius, averageFriction,
                Physics.gravity.magnitude);
        }

        // Aggregated sideways slip across grounded wheels — the signal the drift game-feel ( rumble/trepidation)
        // consumes. Gameplay rules never read this.
        public float GetMaxSidewaysSlip()
        {
            if (wheels == null) return 0f;
            float max = 0f;
            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];
                if (wheel == null || !wheel.TryGetGroundHit(out var hit)) continue;
                float s = Mathf.Abs(hit.sidewaysSlip);
                if (s > max) max = s;
            }
            return max;
        }

        // Forward + sideways slip aggregate across grounded wheels, alongside GetMaxSidewaysSlip.
        public AggregatedWheelSlip GetAggregatedSlipSnapshot()
        {
            if (wheels == null) return AggregatedWheelSlip.Empty;
            var aggregate = AggregatedWheelSlip.Empty;
            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];
                if (wheel == null || !wheel.TryGetGroundHit(out var hit)) continue;
                aggregate = aggregate.Include(hit.forwardSlip, hit.sidewaysSlip);
            }
            return aggregate;
        }

        // Now the estimator itself; the computation and reasons are unchanged (VehicleStoppingQuery has the same fields
        // and clamps).
        public VehicleStoppingEstimate EstimateStopping(VehicleStoppingQuery context)
        {
            float speed = context.SpeedMetersPerSecond;
            float configuredBraking = GetEffectiveServiceBraking();
            float wheelCoverage = wheels != null && wheels.Length > 0
                ? Mathf.Clamp01(brakeWheelCount / (float)wheels.Length)
                : 0.5f;
            float tyreAuthority = Mathf.Lerp(0.25f, 0.55f, wheelCoverage);
            float landingFactor = context.IsGrounded
                ? Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(context.SecondsSinceLanding / 1f))
                : 0.06f;
            float slipFactor = Mathf.Lerp(1f, 0.25f, Mathf.Clamp01(context.Slip / 35f));
            float slopeFactor = Mathf.Lerp(1f, 0.6f, Mathf.Clamp01(Mathf.Abs(context.SlopeDegrees) / 30f));
            float authority = Mathf.Clamp(context.BrakingAuthority * landingFactor * slipFactor * slopeFactor, 0.06f, 1f);
            float effectiveDeceleration = Mathf.Max(0.5f, configuredBraking * tyreAuthority * authority);
            float distance = speed * context.ReactionSeconds
                + speed * speed / (2f * effectiveDeceleration);
            float confidence = context.IsGrounded
                ? Mathf.Lerp(0.35f, 0.9f, Mathf.Clamp01(context.SecondsSinceLanding / 1.25f)) * slipFactor
                : 0.1f;
            return new VehicleStoppingEstimate(distance, tyreAuthority * authority, confidence,
                context.IsGrounded ? "wheel_grounded" : "wheel_airborne");
        }

        private void Awake()
        {
            body ??= GetComponent<Rigidbody>();
            combatVehicle ??= GetComponent<MidgardDriveVehicle>();
            EnsureWheelBindings();

            if (body == null)
            {
                Debug.LogError($"{nameof(WheelColliderVehicleMotor)} requires a {nameof(Rigidbody)}.", this);
                enabled = false;
                return;
            }

            if (combatVehicle == null || combatVehicle.Definition == null)
            {
                Debug.LogError($"{nameof(WheelColliderVehicleMotor)} requires a valid {nameof(MidgardDriveVehicle)} with a definition.", this);
                enabled = false;
                return;
            }

            if (!ValidateWheels())
            {
                enabled = false;
                return;
            }

            RefreshExtensions();
            ApplyChassisSetup();
            UpdateCurrentSpeed();
        }

        private void FixedUpdate()
        {
            if (isRecovering)
            {
                UpdateCurrentSpeed();
                return;
            }

            int stepFrame = Time.frameCount;
            bool previousStepInputMayRepeat = stepFrame == _lastInputStepFrame && _currentInputFromRenderLoop;
            // The hold rule repeats the driver's command, never a modified one.
            if (_inputModifiedThisStep) currentInput = _resolvedInput;
            currentInput = ResolveStepInput(bufferedInput, _inputReceivedSinceStep, currentInput,
                previousStepInputMayRepeat);
            if (_inputReceivedSinceStep)
            {
                _currentInputFromRenderLoop = _lastInputSentFromRenderLoop;
            }
            else if (!previousStepInputMayRepeat)
            {
                _currentInputFromRenderLoop = false;
            }
            bufferedInput = VehicleMotorInput.Zero;
            _inputReceivedSinceStep = false;
            _lastInputStepFrame = stepFrame;
            ApplyInputModifiers(Time.fixedDeltaTime);

            UpdateGroundedState();
            ActiveSuspensionStep?.BeforeSurfaceStep(this, Time.fixedDeltaTime);
            UpdateSurfaceContext();
            ActiveSurfaceResponse?.ResolveSurfaces(wheels, Time.fixedDeltaTime);
            ApplyLaunchAssistIfNeeded();
            ApplySteering();
            ApplyDriveAndBraking();
            ApplyDriftGrip();
            ApplyDownforce();
            ApplyAntiRoll();
            ActiveSuspensionStep?.AfterChassisForces(this, Time.fixedDeltaTime);
            UpdateCurrentSpeed();
            wasGroundedLastFixedUpdate = IsGrounded;
        }

        private void LateUpdate()
        {
            for (var index = 0; index < wheels.Length; index++)
            {
                wheels[index]?.SyncVisualPose();
            }
        }

        public void ApplyInput(VehicleMotorInput input)
        {
            bufferedInput = new VehicleMotorInput(
                Mathf.Max(bufferedInput.Throttle, input.Throttle),
                input.Steer,
                Mathf.Max(bufferedInput.Brake, input.Brake),
                bufferedInput.AllowReverse && input.AllowReverse,
                Mathf.Max(bufferedInput.Handbrake, input.Handbrake)
            );
            _inputReceivedSinceStep = true;
            _lastInputSentFromRenderLoop = !Time.inFixedTimeStep;
        }

        /// <summary>
        /// The input one physics step uses. The command stays "hold": a driver sends every rendered frame, and a frame
        /// with no send releases the controls. New input since the previous step wins (the buffer, combined as
        /// <see cref="ApplyInput"/> documents). With none, the previous step's input repeats only when
        /// <paramref name="previousStepInputMayRepeat"/>: this step runs in the same rendered frame as the previous one
        /// and that input was sent from the render loop (Update), so the driver had no chance to send in between. Stop,
        /// teleport and recovery zero the previous step's input, so they are never undone by a repeat.
        /// </summary>
        internal static VehicleMotorInput ResolveStepInput(VehicleMotorInput bufferedInput, bool inputReceivedSinceLastStep,
            VehicleMotorInput previousStepInput, bool previousStepInputMayRepeat)
        {
            if (inputReceivedSinceLastStep) return bufferedInput;
            return previousStepInputMayRepeat ? previousStepInput : VehicleMotorInput.Zero;
        }

        /// <summary>
        /// Gives a combat impulse a short authoritative motion window.
        /// AI Stop calls remain free to clear input and wheel torque, but
        /// cannot zero the chassis velocity during this window.
        /// </summary>
        internal void ProtectCombatImpulse(float seconds)
        {
            if (seconds <= 0f) return;
            combatImpulseStopProtectionUntil = Mathf.Max(combatImpulseStopProtectionUntil, Time.time + seconds);
        }

        // Neutral capability over the same protection window.
        void IVehicleExternalMotionYield.YieldToExternalMotion(float seconds) => ProtectCombatImpulse(seconds);

        // Self-righting capability over the existing recovery transition.
        float IVehicleSelfRighting.UprightDotThreshold => recoverUprightDotThreshold;

        bool IVehicleSelfRighting.TryBeginRecovery()
        {
            bool wasRecovering = isRecovering;
            BeginRecoverTransition();
            return !wasRecovering && isRecovering;
        }

        public void ResetAfterTeleport()
        {
            currentInput = VehicleMotorInput.Zero;
            bufferedInput = VehicleMotorInput.Zero;
            CurrentSpeed = 0f;
            if (wheels == null) return;
            foreach (VehicleWheelBinding wheel in wheels)
            {
                if (wheel == null || wheel.WheelCollider == null) continue;
                wheel.WheelCollider.rotationSpeed = 0f;
                wheel.SetMotorTorque(0f);
                wheel.SetBrakeTorque(0f);
            }
        }

        public void Stop()
        {
            currentInput = VehicleMotorInput.Zero;
            bufferedInput = VehicleMotorInput.Zero;

            if (Time.time < combatImpulseStopProtectionUntil)
            {
                ApplyWheelTorques(0f, 0f, 0f);
                return;
            }

            var stopBrakeTorque = combatVehicle != null && combatVehicle.Definition != null
                ? combatVehicle.Definition.Braking * brakeTorqueFactor
                : idleBrakeTorque;

            ApplyWheelTorques(0f, stopBrakeTorque, 0f);

            // A hard stop can happen mid-drift, and Stop is also reachable on disable, where no further FixedUpdate
            // would run the recovery lerp. Restore rear grip now so the vehicle can never be parked with reduced
            // lateral stiffness.
            if ((_currentRearDriftGrip != 1f || _currentRearDriftAmount != 0f) && wheels != null)
            {
                _currentRearDriftGrip = 1f;
                _currentRearDriftAmount = 0f;
                var restoreBlend = VehicleDriftBlend.StiffnessOnly(1f);
                for (var index = 0; index < wheels.Length; index++)
                {
                    var wheel = wheels[index];
                    if (wheel == null) continue;
                    wheel.ApplyDriftGripMultiplier(1f);
                    wheel.ApplyDrift(0f, restoreBlend);
                }
            }

            var velocity = body.GetLinearVelocity();
            body.SetLinearVelocity(new Vector3(0f, velocity.y, 0f));
            body.angularVelocity = Vector3.zero;
            CurrentSpeed = 0f;
        }

        internal void BeginRecoverTransition()
        {
            if (!enabled || isRecovering || body == null)
            {
                return;
            }

            if (CurrentSpeed > recoverMaxSpeed)
            {
                return;
            }

            if (Vector3.Dot(transform.up, Vector3.up) >= recoverUprightDotThreshold)
            {
                return;
            }

            StartCoroutine(RecoverRoutine());
        }

        // With userAuthoredRigidbody at None the same values are written in the same order; a PRODUCT DEFAULT flagged
        // as user-authored is skipped. The authored values are captured first so GetRigidbodyAuthority can say what was
        // replaced after the fact.
        private void ApplyChassisSetup()
        {
            _authoredBeforeSetup = AuthoredChassisState.Capture(body, chassisCollider);
            _chassisSetupApplied = true;

            body.mass = combatVehicle.Definition.Mass;
            if (MotorWrites(VehicleRigidbodyProperty.Drag))
            {
                body.SetLinearDamping(0f);
            }
            body.SetAngularDamping(angularDrag);
            if (MotorWrites(VehicleRigidbodyProperty.Interpolation))
            {
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }
            if (MotorWrites(VehicleRigidbodyProperty.CollisionDetectionMode))
            {
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
            body.constraints = RigidbodyConstraints.None;
            body.centerOfMass = centerOfMass;

            if (chassisCollider != null && MotorWrites(VehicleRigidbodyProperty.ChassisPhysicMaterial))
            {
                var contactMaterial = new CompatPhysicsMaterial("WheelChassisLowFriction")
                {
                    dynamicFriction = chassisSurfaceFriction,
                    staticFriction = chassisSurfaceFriction,
                    frictionCombine = CompatPhysicsMaterialCombine.Minimum,
                    bounciness = 0f
                };

                chassisCollider.material = contactMaterial;
            }

            // Derives and writes spring/damper onto each wheel's own authored fields BEFORE ApplyAuthoringToCollider
            // runs, so this stays the single application path -- never a second writer that gets silently reverted.
            ApplySuspensionProfile();

            for (var index = 0; index < wheels.Length; index++)
            {
                wheels[index]?.ApplyAuthoringToCollider();
            }
        }

        /// <summary>
        /// The one axle classification of the motor. Torque and handbrake dispatch, drift grip, steering phase,
        /// suspension mass share and anti-roll pairing all read it. The wheel's authored axle wins; Auto resolves by
        /// the WheelCollider's position along this transform's forward axis (front at local z &gt;= 0).
        /// </summary>
        public VehicleAxle ResolveWheelAxle(VehicleWheelBinding wheel)
        {
            if (wheel == null) return VehicleAxle.Front;
            return VehicleAxleModel.Resolve(wheel.Axle, GetWheelLocalZ(wheel));
        }

        private float GetWheelLocalZ(VehicleWheelBinding wheel)
        {
            var anchor = wheel.WheelCollider != null ? wheel.WheelCollider.transform : wheel.transform;
            return transform.InverseTransformPoint(anchor.position).z;
        }

        /// <summary>The drivetrain and steering the wheels declare, for the Inspector and tests.</summary>
        public VehicleAxleLayout GetAxleLayout()
        {
            bool frontDrives = false, rearDrives = false, frontSteers = false, rearSteers = false;
            int frontCount = 0, rearCount = 0;
            var bindings = GetWheelsForInspection();
            for (var index = 0; index < bindings.Length; index++)
            {
                var wheel = bindings[index];
                if (wheel == null) continue;
                bool isFront = ResolveWheelAxle(wheel) == VehicleAxle.Front;
                if (isFront) frontCount++; else rearCount++;
                if (wheel.CanDrive) { if (isFront) frontDrives = true; else rearDrives = true; }
                if (wheel.CanSteer) { if (isFront) frontSteers = true; else rearSteers = true; }
            }

            return new VehicleAxleLayout(VehicleAxleModel.ClassifyDrive(frontDrives, rearDrives),
                VehicleAxleModel.ClassifySteering(frontSteers, rearSteers), frontCount, rearCount);
        }

        // With the toggle off (default) this is a no-op and every wheel keeps its own authored spring/damper
        // exactly -- byte-identical to pre-.
        private void ApplySuspensionProfile()
        {
            if (!suspensionProfileEnabled || wheels == null || wheels.Length == 0)
            {
                return;
            }

            var definition = combatVehicle != null ? combatVehicle.Definition : null;
            if (definition == null)
            {
                return;
            }

            ComputeAxleMassPerWheel(definition, out var frontMassPerWheel, out var rearMassPerWheel);

            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];
                if (wheel == null || wheel.WheelCollider == null) continue;

                var isFront = ResolveWheelAxle(wheel) == VehicleAxle.Front;
                var massPerWheel = isFront ? frontMassPerWheel : rearMassPerWheel;

                ResolveWheelSuspensionProfile(
                    wheel, isFront, out var frequencyHz, out var dampingRatio, out var travelDistance,
                    out var targetPosition, out var forceAppPointDistance, out var wheelDampingRate);

                SuspensionMath.DeriveSpringDamper(
                    massPerWheel, frequencyHz, dampingRatio, out var spring, out var damper);
                wheel.ApplyDerivedSuspension(
                    spring, damper, travelDistance, targetPosition, forceAppPointDistance, wheelDampingRate);
            }
        }

        private void ComputeAxleMassPerWheel(
            VehicleDefinition definition, out float frontMassPerWheel, out float rearMassPerWheel)
        {
            var frontShare = Mathf.Clamp01(frontAxleMassShare);
            var frontWheelCount = 0;
            var rearWheelCount = 0;

            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];
                if (wheel == null || wheel.WheelCollider == null) continue;
                if (ResolveWheelAxle(wheel) == VehicleAxle.Front) frontWheelCount++; else rearWheelCount++;
            }

            frontMassPerWheel = frontWheelCount > 0
                ? definition.Mass * frontShare / frontWheelCount
                : 0f;
            rearMassPerWheel = rearWheelCount > 0
                ? definition.Mass * (1f - frontShare) / rearWheelCount
                : 0f;
        }

        // Single resolver for the per-wheel override-or-axle profile, shared by the Awake-time authoring path and the
        // runtime reapplication path so both stay in lockstep (never two divergent copies of this resolution).
        private void ResolveWheelSuspensionProfile(
            VehicleWheelBinding wheel, bool isFront,
            out float frequencyHz, out float dampingRatio, out float travelDistance,
            out float targetPosition, out float forceAppPointDistance, out float wheelDampingRate)
        {
            if (wheel.TryGetSuspensionOverride(out var wheelOverride))
            {
                frequencyHz = wheelOverride.frequencyHz;
                dampingRatio = wheelOverride.dampingRatio;
                travelDistance = wheelOverride.travelDistance;
                targetPosition = wheelOverride.targetPosition;
                forceAppPointDistance = wheelOverride.forceAppPointDistance;
                wheelDampingRate = wheelOverride.wheelDampingRate;
            }
            else
            {
                var profile = isFront ? frontAxleSuspension : rearAxleSuspension;
                frequencyHz = profile.frequencyHz;
                dampingRatio = profile.dampingRatio;
                travelDistance = profile.travelDistance;
                targetPosition = profile.targetPosition;
                forceAppPointDistance = profile.forceAppPointDistance;
                wheelDampingRate = profile.wheelDampingRate;
            }
        }

        /// <summary>
        /// The spring, damper and travel the axle profile (or the wheel's override) derives for
        /// <paramref name="wheel"/> from the runtime wheel set, with the same resolvers and arithmetic the start-up
        /// path (ApplySuspensionProfile) writes. False when the axle profile is off, the wheel has no WheelCollider or
        /// the vehicle has no definition. Never writes anything; a suspension extension scales the result and writes
        /// it.
        /// </summary>
        public bool TryResolveWheelSuspension(VehicleWheelBinding wheel, out VehicleWheelSuspensionSettings settings)
        {
            settings = default;
            if (!suspensionProfileEnabled || wheel == null || wheel.WheelCollider == null || wheels == null
                || wheels.Length == 0)
            {
                return false;
            }

            var definition = combatVehicle != null ? combatVehicle.Definition : null;
            if (definition == null)
            {
                return false;
            }

            ComputeAxleMassPerWheel(definition, out var frontMassPerWheel, out var rearMassPerWheel);
            var isFront = ResolveWheelAxle(wheel) == VehicleAxle.Front;
            var massPerWheel = isFront ? frontMassPerWheel : rearMassPerWheel;

            ResolveWheelSuspensionProfile(
                wheel, isFront, out var frequencyHz, out var dampingRatio, out var travelDistance,
                out var targetPosition, out var forceAppPointDistance, out var wheelDampingRate);

            SuspensionMath.DeriveSpringDamper(
                massPerWheel, frequencyHz, dampingRatio, out var spring, out var damper);
            settings = new VehicleWheelSuspensionSettings(
                spring, damper, travelDistance, targetPosition, forceAppPointDistance, wheelDampingRate);
            return true;
        }

        // Semantics preserved exactly: no ground hit (airborne or ungrounded) -> 1 (fully extended).
        public float GetSuspensionTravel01(VehicleWheelBinding wheel) =>
            wheel != null ? ComputeSuspensionTravel(wheel) : 1f;

        // Exposes the authored Hz/zeta so a visual oscillator can mirror the same frequency instead of drifting out of
        // sync with the physical suspension it amplifies. Meaningful regardless of suspensionProfileEnabled -- the
        // field always holds a real authored value (AxleSuspensionProfile.Default when never customized), never a
        // stub/zero.
        public AxleSuspensionProfile FrontAxleSuspensionProfile => frontAxleSuspension;
        public AxleSuspensionProfile RearAxleSuspensionProfile => rearAxleSuspension;

        /// <summary>Whether the axle suspension profile replaces the wheels' own values.</summary>
        public bool SuspensionProfileEnabled => suspensionProfileEnabled;

        /// <summary>
        /// The spring and damper the axle profile (or the wheel's override) derives for <paramref name="wheel"/>, with
        /// the winning path, through the same resolvers ApplySuspensionProfile uses. False when the profile is off (the
        /// wheel's own authored values are used) or no definition is assigned. Never writes anything.
        /// </summary>
        public bool TryGetDerivedWheelSuspension(VehicleWheelBinding wheel, out VehicleWheelSuspensionReport report)
        {
            report = default;
            var chassis = combatVehicle != null ? combatVehicle : GetComponent<MidgardDriveVehicle>();
            var definition = chassis != null ? chassis.Definition : null;
            if (!suspensionProfileEnabled || wheel == null || definition == null)
            {
                return false;
            }

            var isFront = ResolveWheelAxle(wheel) == VehicleAxle.Front;
            ComputeAxleMassPerWheelForInspection(definition, out var frontMassPerWheel, out var rearMassPerWheel);
            var massPerWheel = isFront ? frontMassPerWheel : rearMassPerWheel;

            ResolveWheelSuspensionProfile(
                wheel, isFront, out var frequencyHz, out var dampingRatio, out var travelDistance,
                out var targetPosition, out _, out _);
            SuspensionMath.DeriveSpringDamper(massPerWheel, frequencyHz, dampingRatio, out var spring, out var damper);

            report = new VehicleWheelSuspensionReport(
                wheel.TryGetSuspensionOverride(out _) ? VehicleWheelSuspensionSource.WheelOverride : VehicleWheelSuspensionSource.AxleProfile,
                isFront ? VehicleAxle.Front : VehicleAxle.Rear, massPerWheel, frequencyHz, dampingRatio, spring, damper,
                travelDistance, targetPosition);
            return true;
        }

        // ComputeAxleMassPerWheel over the wheels the Inspector sees (the serialized list, or the children before
        // OnValidate filled it). Same arithmetic; ComputeAxleMassPerWheel itself is left untouched.
        private void ComputeAxleMassPerWheelForInspection(
            VehicleDefinition definition, out float frontMassPerWheel, out float rearMassPerWheel)
        {
            var frontShare = Mathf.Clamp01(frontAxleMassShare);
            var frontWheelCount = 0;
            var rearWheelCount = 0;
            var bindings = GetWheelsForInspection();

            for (var index = 0; index < bindings.Length; index++)
            {
                var wheel = bindings[index];
                if (wheel == null || wheel.WheelCollider == null) continue;
                if (ResolveWheelAxle(wheel) == VehicleAxle.Front) frontWheelCount++; else rearWheelCount++;
            }

            frontMassPerWheel = frontWheelCount > 0 ? definition.Mass * frontShare / frontWheelCount : 0f;
            rearMassPerWheel = rearWheelCount > 0 ? definition.Mass * (1f - frontShare) / rearWheelCount : 0f;
        }

        private bool ValidateWheels()
        {
            if (wheels == null || wheels.Length == 0)
            {
                Debug.LogError($"{nameof(WheelColliderVehicleMotor)} requires at least one {nameof(VehicleWheelBinding)}.", this);
                return false;
            }

            driveWheelCount = 0;
            steerWheelCount = 0;
            brakeWheelCount = 0;

            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];

                if (wheel == null || wheel.WheelCollider == null)
                {
                    Debug.LogError($"{nameof(WheelColliderVehicleMotor)} requires every wheel binding to reference a WheelCollider.", this);
                    return false;
                }

                if (wheel.CanDrive)
                {
                    driveWheelCount++;
                }

                if (wheel.CanSteer)
                {
                    steerWheelCount++;
                }

                if (wheel.CanBrake)
                {
                    brakeWheelCount++;
                }
            }

            if (driveWheelCount == 0)
            {
                Debug.LogError($"{nameof(WheelColliderVehicleMotor)} requires at least one drive wheel.", this);
                return false;
            }

            if (steerWheelCount == 0)
            {
                Debug.LogError($"{nameof(WheelColliderVehicleMotor)} requires at least one steering wheel.", this);
                return false;
            }

            if (brakeWheelCount == 0)
            {
                Debug.LogError($"{nameof(WheelColliderVehicleMotor)} requires at least one braking wheel.", this);
                return false;
            }

            return true;
        }

        private void UpdateGroundedState()
        {
            IsGrounded = false;

            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];

                if (wheel == null || !wheel.ContributesGrounding)
                {
                    continue;
                }

                if (wheel.IsGrounded)
                {
                    IsGrounded = true;
                    return;
                }
            }
        }

        private void ApplySteering()
        {
            var forwardSpeed = GetForwardSpeed();
            var speedRatio = combatVehicle.Definition.MaxSpeed <= 0f
                ? 0f
                : Mathf.Clamp01(Mathf.Abs(forwardSpeed) / combatVehicle.Definition.MaxSpeed);
            float steeringMultiplier = Mathf.Lerp(_aiHandling.LowSpeedSteerMultiplier, _aiHandling.HighSpeedSteerMultiplier, speedRatio);
            var steerLimit = ResolveSteerLimit(maxSteerAngleAtLowSpeed, maxSteerAngleAtHighSpeed, speedRatio, steerSpeedCurve)
                * steeringMultiplier;
            var targetSteerAngle = currentInput.Steer * steerLimit;

            var steerStep = Mathf.Max(steerAngleResponse, combatVehicle.Definition.TurnSpeed) * _aiHandling.SteerResponseMultiplier * Time.fixedDeltaTime;

            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];

                if (wheel == null || !wheel.CanSteer)
                {
                    continue;
                }

                // A rear-axle steering wheel turns against the command (counter-phase), so rear and 4-wheel steering
                // yaw the way the driver asks.
                var wheelTargetSteerAngle = targetSteerAngle * VehicleAxleModel.SteerPhase(ResolveWheelAxle(wheel));
                var currentSteerAngle = wheel.WheelCollider.steerAngle;
                wheel.SetSteerAngle(Mathf.MoveTowards(currentSteerAngle, wheelTargetSteerAngle, steerStep));
            }
        }

        /// <summary>
        /// The steering limit at a speed ratio (0 = stopped, 1 = top speed), in degrees. Otherwise <c>high + (low -
        /// high) * (1 - ratio)^curve</c>: the same two end points, falling faster with speed when the curve is above 1.
        /// Pure so <c>SteeringLimitCurveF14gTests</c> pins it.
        /// </summary>
        internal static float ResolveSteerLimit(float low, float high, float speedRatio, float curve)
        {
            if (curve == 1f) return Mathf.Lerp(low, high, speedRatio);
            float remaining = 1f - Mathf.Clamp01(speedRatio);
            return high + (low - high) * Mathf.Pow(remaining, Mathf.Max(0.1f, curve));
        }

        // Same body; the assist arrives clamped by its constructor, as AIHandlingSettings did.
        public void SetHandlingAssist(VehicleHandlingAssist settings)
        {
            _aiHandling = settings;
            ApplyAIGrip(settings.LateralGripMultiplier);
            ApplyAILongitudinalGrip(settings.LongitudinalGripMultiplier);
        }

        public void ClearHandlingAssist()
        {
            _aiHandling = VehicleHandlingAssist.None;
            ApplyAIGrip(1f);
            ApplyAILongitudinalGrip(1f);
        }

        private void ApplyAIGrip(float multiplier)
        {
            if (wheels == null) return;
            for (var index = 0; index < wheels.Length; index++)
                wheels[index]?.ApplyAIGripMultiplier(multiplier);
        }

        // Dispatches the AI-only forward/longitudinal authority to every wheel, mirroring
        // ApplyAIGrip's lateral dispatch.
        private void ApplyAILongitudinalGrip(float multiplier)
        {
            if (wheels == null) return;
            for (var index = 0; index < wheels.Length; index++)
                wheels[index]?.ApplyAILongitudinalGripMultiplier(multiplier);
        }

        private void ApplyDriveAndBraking()
        {
            var definition = combatVehicle.Definition;
            var forwardSpeed = GetForwardSpeed();
            // The surface max-speed gate.
            var effectiveMaxSpeed = definition.MaxSpeed * SurfaceMaxSpeedMultiplier * SpeedLimitMultiplier;
            var reverseMaxSpeed = effectiveMaxSpeed * reverseSpeedFactor;
            var motorTorque = 0f;
            var brakeTorque = 0f;

            if (currentInput.Throttle > 0f && forwardSpeed < effectiveMaxSpeed)
            {
                motorTorque = currentInput.Throttle * definition.Acceleration * motorTorqueFactor
                    * _aiHandling.DriveTorqueMultiplier;

                // Climb assist gated by the terrain's measured slope band (lastGroundedSurfaceNormal, refreshed this
                // same tick by UpdateSurfaceContext) instead of the authored VehicleSurfaceCategory -- geometry nobody
                // explicitly tagged Traversable/Launchable still gets assist purely from being steep.
                var slopeBand = SlopeBandClassifier.Classify(lastGroundedSurfaceNormal.y);
                var climbAssistSpeedLimit = slopeBand == SlopeBand.Ramp || slopeBand == SlopeBand.SteepRamp
                    ? launchableClimbAssistSpeed : traversableClimbAssistSpeed;
                if (Mathf.Abs(forwardSpeed) <= climbAssistSpeedLimit)
                {
                    motorTorque *= ClimbCapabilityMath.ResolveBandTorqueMultiplier(
                        slopeBand, traversableClimbTorqueMultiplier, launchableClimbTorqueMultiplier);
                }
            }

            if (currentInput.Brake > 0f)
            {
                // `MotorTorque = 0f;` in the two branches below keeps the throttle's torque with Throttle While Braking
                // on (KeepThrottleWhileBraking).
                if (!currentInput.AllowReverse)
                {
                    motorTorque = KeepThrottleWhileBraking(motorTorque, throttleWhileBraking, currentInput.Throttle);
                    brakeTorque = currentInput.Brake * GetEffectiveServiceBraking() * brakeTorqueFactor;
                }
                else if (forwardSpeed > 0.5f)
                {
                    motorTorque = KeepThrottleWhileBraking(motorTorque, throttleWhileBraking, currentInput.Throttle);
                    brakeTorque = currentInput.Brake * GetEffectiveServiceBraking() * brakeTorqueFactor;
                }
                else
                {
                    motorTorque = -currentInput.Brake * definition.Acceleration * motorTorqueFactor
                        * _aiHandling.DriveTorqueMultiplier;

                    if (forwardSpeed <= -reverseMaxSpeed)
                    {
                        motorTorque = 0f;
                        brakeTorque = currentInput.Brake * GetEffectiveServiceBraking() * brakeTorqueFactor;
                    }
                }
            }
            else if (currentInput.Throttle <= 0f)
            {
                brakeTorque = idleBrakeTorque;
            }

            if (forwardSpeed >= effectiveMaxSpeed && motorTorque > 0f)
            {
                motorTorque = 0f;
            }

            if (forwardSpeed <= -reverseMaxSpeed && motorTorque < 0f)
            {
                motorTorque = 0f;
            }

            // An engine and gearbox replace the LITE total; the differential splits it per wheel below.
            motorTorque = ResolveDrivetrainTorque(motorTorque, forwardSpeed, effectiveMaxSpeed, reverseMaxSpeed);
            var perDriveWheelTorque = driveWheelCount > 0 ? motorTorque / driveWheelCount : 0f;
            // Handbrake brake torque, applied to the rear axle only.
            bool handbrakeActive = currentInput.Handbrake > 0f;
            float handbrakeTorque = 0f;
            if (handbrakeActive)
            {
                if (definition != null)
                {
                    handbrakeTorque = currentInput.Handbrake * definition.Braking
                        * brakeTorqueFactor * ResolveRearBrakeScale();
                }
                else if (!_warnedMissingDefinitionForHandbrake)
                {
                    // Without a definition there is no Braking value, so the rear brake would be
                    // silently absent while the drive cut and grip reduction still applied — a
                    // half-handbrake that reads as a physics bug. Say so once.
                    _warnedMissingDefinitionForHandbrake = true;
                    Debug.LogWarning(
                        $"[{nameof(WheelColliderVehicleMotor)}] Handbrake requested with no " +
                        "VehicleDefinition: rear brake torque is unavailable, only the drive cut " +
                        "and grip reduction will apply.", this);
                }
            }

            // The front share of the service brake while the handbrake is held without throttle or brake.
            float frontHandbrakeBrake = handbrakeActive && currentInput.Throttle <= 0f && currentInput.Brake <= 0f
                ? currentInput.Handbrake * handbrakeFrontBrakeShare * GetEffectiveServiceBraking() * brakeTorqueFactor
                : 0f;
            ApplyWheelTorques(perDriveWheelTorque, brakeTorque, forwardSpeed,
                handbrakeTorque, handbrakeActive, currentInput.Brake > 0f, frontHandbrakeBrake);
        }

        // ---- drive extensions

        // Runs the input modifiers on the driver's command of this step. Without an active one the command stays untouched
        // and nothing else changes.
        private void ApplyInputModifiers(float deltaTime)
        {
            _resolvedInput = currentInput;
            _inputModifiedThisStep = false;
            if (_inputModifiers.Length == 0) return;
            var input = currentInput;
            foreach (var modifier in _inputModifiers)
            {
                if (!IsActive(modifier)) continue;
                input = modifier.ModifyInput(input, this, deltaTime);
                _inputModifiedThisStep = true;
            }
            currentInput = input;
        }

        private float ResolveDrivetrainTorque(float liteTorque, float forwardSpeed, float maxSpeed, float reverseMaxSpeed)
        {
            _stepDrivetrainActive = false;
            _stepEngineBrakeTorque = 0f;
            _lastDriveTorque = liteTorque;
            var drivetrain = ActiveDrivetrain;
            if (drivetrain == null || combatVehicle == null || combatVehicle.Definition == null) return liteTorque;
            var result = drivetrain.ResolveDrive(new VehicleDriveRequest(currentInput, forwardSpeed, maxSpeed, reverseMaxSpeed,
                liteTorque, PeakDriveTorque, Time.fixedDeltaTime));
            _stepDrivetrainActive = true;
            _stepEngineBrakeTorque = Mathf.Max(0f, result.EngineBrakeTorque);
            _lastDriveTorque = result.DriveTorque;
            return result.DriveTorque;
        }

        // WheelDrive arrives as total / driven wheels (or 0 where the handbrake cut it); it leaves as total x share.
        private void ApplyDrivetrainShare(int index, VehicleWheelBinding wheel, ref float wheelDrive, ref float wheelBrake)
        {
            float share = Mathf.Max(0f, _drivetrain.GetDriveShare(index));
            if (wheelDrive != 0f) wheelDrive = wheelDrive * driveWheelCount * share;
            if (wheel.CanDrive && _stepEngineBrakeTorque > 0f) wheelBrake += _stepEngineBrakeTorque * share;
        }

        private void ApplyWheelTorqueModifiers(int index, VehicleWheelBinding wheel, float forwardSpeed,
            ref float wheelDrive, ref float wheelBrake)
        {
            var context = new VehicleWheelTorqueContext(index, wheel, ResolveWheelAxle(wheel), forwardSpeed, currentInput,
                Time.fixedDeltaTime);
            foreach (var modifier in _wheelTorqueModifiers)
            {
                if (!IsActive(modifier)) continue;
                modifier.ModifyWheelTorque(in context, ref wheelDrive, ref wheelBrake);
                wheelBrake = Mathf.Max(0f, wheelBrake);
            }
        }

        private float GetEffectiveServiceBraking()
        {
            var authoredBraking = combatVehicle != null && combatVehicle.Definition != null
                ? combatVehicle.Definition.Braking
                : 1f;
            return Mathf.Max(0.1f, authoredBraking) * _aiHandling.BrakingMultiplier;
        }

        private void ApplyWheelTorques(float driveTorque, float brakeTorque, float forwardSpeed)
            => ApplyWheelTorques(driveTorque, brakeTorque, forwardSpeed, 0f, false, false);

        /// <summary>
        /// Per-axle torque resolution, pure so it can be tested without a scene. Rear axle while drifting: drive cut,
        /// handbrake brake torque applied (never below a service brake the driver is already asking for). Front axle
        /// while drifting: keeps drive and service brake, so trail-braking works and the handbrake does not become a
        /// parking brake that kills the momentum. The one thing suppressed up front is the idle coast brake, which would
        /// drag the car down at the moment it should carry speed. With <paramref name="handbrakeActive"/> false both
        /// axles get the same dispatch.
        /// </summary>
        internal static void ResolveWheelTorques(bool isRear, float driveTorque, float brakeTorque,
            float handbrakeTorque, bool handbrakeActive, bool driverBraking,
            out float wheelDrive, out float wheelBrake)
        {
            wheelDrive = driveTorque;
            wheelBrake = brakeTorque;

            if (!handbrakeActive) return;

            if (isRear)
            {
                wheelDrive = 0f;
                wheelBrake = Mathf.Max(brakeTorque, handbrakeTorque);
                return;
            }

            if (!driverBraking) wheelBrake = 0f;
        }

        /// <summary>
        /// <see cref="ResolveWheelTorques(bool,float,float,float,bool,bool,out float,out float)"/> plus the front
        /// axle's handbrake brake. With the handbrake held and no service brake, the front takes
        /// <paramref name="frontHandbrakeBrake"/> instead of 0. Every other case is the six-argument rule unchanged.
        /// Pure so <c>HandbrakeFrontBrakeF14gTests</c> pins it.
        /// </summary>
        internal static void ResolveWheelTorques(bool isRear, float driveTorque, float brakeTorque,
            float handbrakeTorque, bool handbrakeActive, bool driverBraking, float frontHandbrakeBrake,
            out float wheelDrive, out float wheelBrake)
        {
            ResolveWheelTorques(isRear, driveTorque, brakeTorque, handbrakeTorque, handbrakeActive, driverBraking,
                out wheelDrive, out wheelBrake);
            if (handbrakeActive && !isRear && !driverBraking) wheelBrake = Mathf.Max(0f, frontHandbrakeBrake);
        }

        private void ApplyWheelTorques(float driveTorque, float brakeTorque, float forwardSpeed,
            float handbrakeTorque, bool handbrakeActive, bool driverBraking)
            => ApplyWheelTorques(driveTorque, brakeTorque, forwardSpeed, handbrakeTorque, handbrakeActive, driverBraking, 0f);

        private void ApplyWheelTorques(float driveTorque, float brakeTorque, float forwardSpeed,
            float handbrakeTorque, bool handbrakeActive, bool driverBraking, float frontHandbrakeBrake)
        {
            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];

                if (wheel == null)
                {
                    continue;
                }

                bool isRear = ResolveWheelAxle(wheel) == VehicleAxle.Rear;
                // FrontHandbrakeBrake (0 = the six-argument rule exactly).
                ResolveWheelTorques(isRear, driveTorque, brakeTorque, handbrakeTorque,
                    handbrakeActive, driverBraking, frontHandbrakeBrake, out float wheelDrive, out float wheelBrake);
                // The differential's share instead of the even split, and the engine brake on the driven wheels; only
                // with an active drivetrain.
                if (_stepDrivetrainActive) ApplyDrivetrainShare(index, wheel, ref wheelDrive, ref wheelBrake);
                if (wheel.WheelCollider != null && combatVehicle != null && combatVehicle.Definition != null)
                {
                    // X SpeedLimitMultiplier (1 without a speed-limit modifier).
                    float maxSpeed = combatVehicle.Definition.MaxSpeed * SurfaceMaxSpeedMultiplier * SpeedLimitMultiplier;
                    wheelDrive = LimitWheelDriveTorque(wheelDrive, wheel.WheelCollider.rpm,
                        wheel.WheelCollider.radius, maxSpeed, maxSpeed * reverseSpeedFactor);
                }
                // ABS, traction and stability control, boost, in their Order.
                if (_wheelTorqueModifiers.Length > 0)
                    ApplyWheelTorqueModifiers(index, wheel, forwardSpeed, ref wheelDrive, ref wheelBrake);

                // The two-writer brake rule. Surface rolling resistance is summed onto the drive/braking contribution
                // through the overload — never overwriting it. Contributes only when this wheel is actually in contact.
                float rollingResistance = ResolveRollingResistanceForMotion(
                    ResolveRollingResistance(index), wheelDrive, forwardSpeed);
                // An undriven wheel (the rear of a front-drive car, the front of a rear-drive one) also gets the
                // residual ramped in with speed while the vehicle is driven; it kept the full residual, which at zero
                // rpm is a static brake, locked the free wheels and held the car at 0 km/h on dirt, sand or mud with
                // the driven wheels spinning (probe).
                rollingResistance = ResolveRollingResistanceForUndrivenWheel(rollingResistance, wheelDrive, driveTorque, forwardSpeed);
                // No rolling resistance on a wheel that is not turning. A WheelCollider with any brake torque at zero
                // rpm holds the wheel with static friction: the truck's front wheels stayed locked with 1489 N·m of
                // drive and 30 N·m of residual, the hatch's free rear wheels locked once the ramp reached 30 N·m and
                // the car was dragged on them (probe debug).
                rollingResistance = ResolveRollingResistanceAtWheelRpm(rollingResistance, wheel.WheelCollider.rpm);

                wheel.SetMotorTorque(wheelDrive);
                wheel.SetBrakeTorque(wheelBrake, rollingResistance);

                if (!showWheelDebug)
                {
                    continue;
                }

                Debug.Log(
                    $"[{nameof(WheelColliderVehicleMotor)}] {wheel.name} grounded={wheel.IsGrounded} steer={wheel.WheelCollider.steerAngle:F1} " +
                    $"motor={wheel.WheelCollider.motorTorque:F1} brake={wheel.WheelCollider.brakeTorque:F1} speed={forwardSpeed:F2}"
                    + (handbrakeActive && isRear ? " hb" : string.Empty),
                    wheel);
            }
        }

        /// <summary>
        /// The drive torque while the service brake is held going forward: 0 (the brake cuts the throttle), or the
        /// throttle's own torque with left-foot braking on and the throttle pressed. Pure so EditMode tests pin it.
        /// </summary>
        public static float KeepThrottleWhileBraking(float throttleTorque, bool throttleWhileBraking, float throttle) =>
            throttleWhileBraking && throttle > 0f ? throttleTorque : 0f;

        /// <summary>Left-foot braking: the throttle keeps driving while the brake is held going forward.</summary>
        public bool ThrottleWhileBraking { get => throttleWhileBraking; set => throttleWhileBraking = value; }

        /// <summary>
        /// W21: chassis speed alone cannot limit an airborne/pinned wheel. Stop adding
        /// torque at its authored rim-speed limit; never clamp body velocity or wheel RPM.
        /// Opposite torque remains available to dissipate spin before changing direction.
        /// </summary>
        public static float LimitWheelDriveTorque(float torque, float rpm, float radius,
            float maximumForwardSpeed, float maximumReverseSpeed)
        {
            float rimSpeed = rpm * (2f * Mathf.PI / 60f) * Mathf.Max(0.01f, radius);
            if (torque > 0f && rimSpeed >= Mathf.Max(0f, maximumForwardSpeed)) return 0f;
            if (torque < 0f && rimSpeed <= -Mathf.Max(0f, maximumReverseSpeed)) return 0f;
            return torque;
        }

        // Rear-axle lateral grip modulation for the handbrake/drift. While the handbrake is held, rear grip eases
        // toward driftGripFloor; on release it lerps back to 1 with driftGripRecoveryTau (fast, not a step — avoids
        // drift-end snap). Front wheels are never touched (driver must be able to counter-steer). The grip is applied
        // through VehicleWheelBinding.ApplyDriftGripMultiplier, which composes with the AI grip path via
        // SurfaceGripComposer (no clobber).
        /// <summary>
        /// One step of the rear-axle drift grip. Pure so <c>DriftRecoveryTests</c> can pin the recovery shape without a
        /// physics scene. Exponential ease toward the target (never a step — a step at drift exit snaps the rear and
        /// spins the car), with an exact snap to 1.0 once inside the epsilon. The snap matters beyond tidiness: an
        /// exponential lerp approaches 1 without reaching it, so without it the wheel would sit a hair below its
        /// authored stiffness forever after a drift.
        /// </summary>
        internal static float ResolveDriftGrip(float current, float handbrake, float gripFloor,
            float tau, float dt)
        {
            float target = handbrake > 0f
                ? Mathf.Lerp(1f, Mathf.Clamp01(gripFloor), Mathf.Clamp01(handbrake))
                : 1f;

            float next = dt <= 0f || tau <= 0f
                ? target
                : Mathf.Lerp(current, target, 1f - Mathf.Exp(-dt / tau));

            return Mathf.Abs(next - 1f) < 1e-4f ? 1f : next;
        }

        /// <summary>
        /// The vehicle's drift tuning (a VehicleDriftProfileAsset; PRO ships the VehicleDriftProfile), or null for the
        /// motor's own rear grip reduction.
        /// </summary>
        private VehicleDriftProfileAsset ResolveDriftProfile() =>
            combatVehicle != null && combatVehicle.Definition != null
                ? combatVehicle.Definition.DriftProfile
                : null;

        private float ResolveRearBrakeScale()
        {
            var profile = ResolveDriftProfile();
            return profile != null ? profile.RearBrakeScale : handbrakeBrakeScale;
        }

        // They moved, unchanged, to the PRO VehicleDriftProfile, whose ResolveNextDriftAmount composes them exactly as
        // ApplyDriftGrip did. ResolveDriftGrip above (the LITE handbrake) stays.

        private void ApplyDriftGrip()
        {
            if (wheels == null) return;

            var profile = ResolveDriftProfile();
            if (profile == null)
            {
                ApplyLegacyDriftGrip();
                return;
            }

            // The minimum-speed gate, the yaw containment and the engage/recovery step were computed here from the
            // profile's fields; the profile computes them now (VehicleDriftProfileAsset.ResolveNextDriftAmount), from
            // the same inputs in the same order. The brake torque is still resolved separately in ApplyDriveAndBraking.
            float forwardSpeed = GetForwardSpeed();
            float yawRateDeg = body != null
                ? Mathf.Abs(Vector3.Dot(body.angularVelocity, transform.up) * Mathf.Rad2Deg)
                : 0f;
            float next = profile.ResolveNextDriftAmount(_currentRearDriftAmount, currentInput.Handbrake, forwardSpeed,
                yawRateDeg, Time.fixedDeltaTime);

            if (next == 0f && _currentRearDriftAmount == 0f) return;
            _currentRearDriftAmount = next;

            var blend = profile.Blend;
            float frontMultiplier = profile.FrontGripMultiplier;
            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];
                if (wheel == null) continue;
                if (ResolveWheelAxle(wheel) == VehicleAxle.Front)
                {
                    // Fronts stay at full grip unless the profile deliberately says otherwise —
                    // front grip is what the driver counter-steers with.
                    if (!Mathf.Approximately(frontMultiplier, 1f))
                        wheel.ApplyDrift(_currentRearDriftAmount,
                            VehicleDriftBlend.StiffnessOnly(frontMultiplier));
                    continue;
                }

                wheel.ApplyDrift(_currentRearDriftAmount, blend);
            }
        }

        // Pre-path, kept for vehicles with no drift profile: scales stiffness only.
        private void ApplyLegacyDriftGrip()
        {
            float next = ResolveDriftGrip(_currentRearDriftGrip, currentInput.Handbrake,
                driftGripFloor, driftGripRecoveryTau, Time.fixedDeltaTime);

            // Already at the authored baseline and staying there: skip the per-tick WheelCollider
            // friction write entirely.
            if (next == 1f && _currentRearDriftGrip == 1f) return;
            _currentRearDriftGrip = next;

            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];
                if (wheel == null || ResolveWheelAxle(wheel) != VehicleAxle.Rear) continue;
                wheel.ApplyDriftGripMultiplier(_currentRearDriftGrip);
            }
        }

        private void ApplyDownforce()
        {
            if (!IsGrounded || extraDownforce <= 0f)
            {
                return;
            }

            var definition = combatVehicle.Definition;
            var speedRatio = definition.MaxSpeed <= 0f
                ? 0f
                : Mathf.Clamp01(CurrentSpeed / definition.MaxSpeed);

            if (speedRatio <= 0f)
            {
                return;
            }

            // The material downforce multiplier composes with the existing role-axis multiplier; neutral (1) unless a
            // contact wheel authored a profile.
            body.AddForce(
                -transform.up * extraDownforce * speedRatio
                * GetSurfaceDownforceMultiplier(currentSurfaceCategory) * SurfaceDownforceMultiplier,
                ForceMode.Acceleration);
        }

        // Anti-roll bar per axle (the usual Unity pattern): moves force between the two wheels of an axle in proportion
        // to the difference of their suspension compression.
        private void ApplyAntiRoll()
        {
            if (antiRollStiffness <= 0f || wheels == null)
            {
                return;
            }

            VehicleWheelBinding frontLeft = null, frontRight = null, rearLeft = null, rearRight = null;
            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];
                if (wheel == null || wheel.WheelCollider == null) continue;
                var local = transform.InverseTransformPoint(wheel.WheelCollider.transform.position);
                // Left/right still splits on local.x.
                if (ResolveWheelAxle(wheel) == VehicleAxle.Front)
                {
                    if (local.x < 0f) frontLeft = wheel; else frontRight = wheel;
                }
                else
                {
                    if (local.x < 0f) rearLeft = wheel; else rearRight = wheel;
                }
            }

            // Each axle at its share of the stiffness (AntiRollAxleStiffness; 0.5 = antiRollStiffness on both, the two
            // calls of ApplyAntiRollAxle(left, right) before).
            ApplyAntiRollAxle(frontLeft, frontRight, AntiRollAxleStiffness(antiRollStiffness, antiRollFrontShare, true));
            ApplyAntiRollAxle(rearLeft, rearRight, AntiRollAxleStiffness(antiRollStiffness, antiRollFrontShare, false));
        }

        /// <summary>
        /// One axle's anti-roll stiffness: <paramref name="stiffness"/> x 2 x the axle's share
        /// (<paramref name="frontShare"/> for the front, 1 - it for the rear), so 0.5 gives both axles the stiffness as
        /// it is. Pure so EditMode tests pin it.
        /// </summary>
        public static float AntiRollAxleStiffness(float stiffness, float frontShare, bool front) =>
            Mathf.Max(0f, stiffness) * 2f * (front ? Mathf.Clamp01(frontShare) : 1f - Mathf.Clamp01(frontShare));

        /// <summary>The anti-roll stiffness (N/m of travel difference) and its front share; for setups changed at
        /// runtime.</summary>
        public float AntiRollStiffness { get => antiRollStiffness; set => antiRollStiffness = Mathf.Max(0f, value); }

        public float AntiRollFrontShare { get => antiRollFrontShare; set => antiRollFrontShare = Mathf.Clamp01(value); }

        private void ApplyAntiRollAxle(VehicleWheelBinding left, VehicleWheelBinding right)
            => ApplyAntiRollAxle(left, right, antiRollStiffness);

        private void ApplyAntiRollAxle(VehicleWheelBinding left, VehicleWheelBinding right, float stiffness)
        {
            if (left == null || right == null)
            {
                return;
            }

            float travelLeft = ComputeSuspensionTravel(left);
            float travelRight = ComputeSuspensionTravel(right);
            float force = (travelLeft - travelRight) * stiffness;

            if (left.IsGrounded)
            {
                body.AddForceAtPosition(left.WheelCollider.transform.up * -force, left.WheelCollider.transform.position);
            }
            if (right.IsGrounded)
            {
                body.AddForceAtPosition(right.WheelCollider.transform.up * force, right.WheelCollider.transform.position);
            }
        }

        // 0 = suspension fully compressed, 1 = fully extended (wheel in the air).
        private float ComputeSuspensionTravel(VehicleWheelBinding wheel)
        {
            if (!wheel.TryGetGroundHit(out var hit))
            {
                return 1f;
            }

            var collider = wheel.WheelCollider;
            float travel = (-collider.transform.InverseTransformPoint(hit.point).y - collider.radius)
                           / Mathf.Max(0.01f, collider.suspensionDistance);
            return Mathf.Clamp01(travel);
        }

        private float GetForwardSpeed()
        {
            return Vector3.Dot(body.GetLinearVelocity(), transform.forward);
        }

        private void UpdateCurrentSpeed()
        {
            CurrentSpeed = Vector3.ProjectOnPlane(body.GetLinearVelocity(), Vector3.up).magnitude;
        }

        private void EnsureWheelBindings()
        {
            if (wheels != null && wheels.Length > 0)
            {
                return;
            }

            wheels = GetComponentsInChildren<VehicleWheelBinding>(true);
        }

#if UNITY_EDITOR
        // Auto-wiring when the component is added (or Reset from its menu), the same resolution OnValidate already
        // performs, so the references never need to be assigned by hand.
        private void Reset()
        {
            body = GetComponent<Rigidbody>();
            combatVehicle = GetComponent<MidgardDriveVehicle>();
            chassisCollider = GetComponent<Collider>();
            wheels = GetComponentsInChildren<VehicleWheelBinding>(true);
        }

        private void OnValidate()
        {
            body ??= GetComponent<Rigidbody>();
            combatVehicle ??= GetComponent<MidgardDriveVehicle>();

            if (chassisCollider == null)
            {
                chassisCollider = GetComponent<Collider>();
            }

            wheels = GetComponentsInChildren<VehicleWheelBinding>(true);

            reverseSpeedFactor = Mathf.Clamp(reverseSpeedFactor, 0.1f, 1f);
            motorTorqueFactor = Mathf.Max(0.1f, motorTorqueFactor);
            brakeTorqueFactor = Mathf.Max(0.1f, brakeTorqueFactor);
            angularDrag = Mathf.Max(0f, angularDrag);
            antiRollStiffness = Mathf.Max(0f, antiRollStiffness);
            idleBrakeTorque = Mathf.Max(0f, idleBrakeTorque);
            extraDownforce = Mathf.Max(0f, extraDownforce);
            traversableDownforceMultiplier = Mathf.Clamp01(traversableDownforceMultiplier);
            launchableDownforceMultiplier = Mathf.Clamp01(launchableDownforceMultiplier);
            softBlockerDownforceMultiplier = Mathf.Max(0f, softBlockerDownforceMultiplier);
            launchAssistMinSpeed = Mathf.Max(0f, launchAssistMinSpeed);
            launchAssistVelocityBoost = Mathf.Max(0f, launchAssistVelocityBoost);
            traversableClimbAssistSpeed = Mathf.Max(0f, traversableClimbAssistSpeed);
            traversableClimbTorqueMultiplier = Mathf.Max(1f, traversableClimbTorqueMultiplier);
            launchableClimbAssistSpeed = Mathf.Max(0f, launchableClimbAssistSpeed);
            launchableClimbTorqueMultiplier = Mathf.Max(1f, launchableClimbTorqueMultiplier);
            maxSteerAngleAtLowSpeed = Mathf.Max(0f, maxSteerAngleAtLowSpeed);
            // This line was maxSteerAngleAtHighSpeed = Mathf.Clamp(maxSteerAngleAtHighSpeed, 0f,
            // maxSteerAngleAtLowSpeed); a silent rewrite of the author's value whenever it exceeded the low-speed
            // angle. The Inspector now reports it (rule VEH013) and its Fix applies the same correction; only the
            // single-field bound stays here. The runtime reads the authored pair as is (Lerp from low to high), exactly
            // as it did for any value the clamp let through.
            maxSteerAngleAtHighSpeed = Mathf.Max(0f, maxSteerAngleAtHighSpeed);
            steerAngleResponse = Mathf.Max(0f, steerAngleResponse);
            chassisSurfaceFriction = Mathf.Clamp01(chassisSurfaceFriction);
            recoverMaxSpeed = Mathf.Max(0f, recoverMaxSpeed);
            recoverUprightDotThreshold = Mathf.Clamp(recoverUprightDotThreshold, -1f, 1f);
            recoverLiftHeight = Mathf.Max(0f, recoverLiftHeight);
            recoverTransitionDuration = Mathf.Max(0.05f, recoverTransitionDuration);

            frontAxleMassShare = Mathf.Clamp01(frontAxleMassShare);
            ValidateAxleProfile(ref frontAxleSuspension, "front");
            ValidateAxleProfile(ref rearAxleSuspension, "rear");
        }

        // Clamps to sane ranges and warns above the fixed-timestep stability ceiling.
        private void ValidateAxleProfile(ref AxleSuspensionProfile profile, string axleName)
        {
            profile.frequencyHz = Mathf.Max(0.01f, profile.frequencyHz);
            profile.dampingRatio = Mathf.Max(0f, profile.dampingRatio);
            profile.travelDistance = Mathf.Max(0.01f, profile.travelDistance);
            profile.targetPosition = Mathf.Clamp01(profile.targetPosition);
            profile.forceAppPointDistance = Mathf.Max(0f, profile.forceAppPointDistance);
            profile.wheelDampingRate = Mathf.Max(0f, profile.wheelDampingRate);

            // The ceiling is derived from the project's fixed timestep (3 Hz at 0.02 s).
            var ceilingHz = VehiclePhysicsEnvironment.CurrentMaxStableSuspensionFrequencyHz;
            if (suspensionProfileEnabled && profile.frequencyHz > ceilingHz)
            {
                Debug.LogWarning(
                    $"[{nameof(WheelColliderVehicleMotor)}] {axleName} axle suspension frequency " +
                    $"{profile.frequencyHz:F2}Hz exceeds the ~{ceilingHz:F1}Hz " +
                    $"stability ceiling for the {Time.fixedDeltaTime:0.####}s fixed timestep (T14-04); the spring may explode.",
                    this);
            }
        }
#endif

        private void UpdateSurfaceContext()
        {
            currentSurfaceCategory = VehicleSurfaceCategory.None;
            var accumulatedNormal = Vector3.zero;
            var normalCount = 0;

            for (var index = 0; index < wheels.Length; index++)
            {
                var wheel = wheels[index];

                if (wheel == null || !wheel.TryGetGroundHit(out var hit))
                {
                    continue;
                }

                var category = VehicleSurfaceAuthoring.ResolveCategory(hit.collider, hit.point);

                if (GetSurfacePriority(category) > GetSurfacePriority(currentSurfaceCategory))
                {
                    currentSurfaceCategory = category;
                }

                accumulatedNormal += hit.normal;
                normalCount++;
            }

            if (IsGrounded && normalCount > 0)
            {
                lastGroundedSurfaceNormal = accumulatedNormal.normalized;
                lastGroundedSurfaceCategory = currentSurfaceCategory;
            }
            else if (IsGrounded)
            {
                lastGroundedSurfaceNormal = Vector3.up;
                lastGroundedSurfaceCategory = currentSurfaceCategory;
            }
        }

        // They moved, unchanged, to the PRO module VehicleSurfaceResponse, which the motor calls through
        // IVehicleSurfaceResponse in the same FixedUpdate slot.

        // Residual rolling resistance for one wheel, resolved from this tick's per-wheel profile. Contributes only for
        // wheels actually in contact; asphalt/unauthored surfaces contribute zero. read from the surface extension (0
        // without one).
        private float ResolveRollingResistance(int wheelIndex)
        {
            var response = ActiveSurfaceResponse;
            return response != null ? response.GetRollingResistanceTorque(wheelIndex) : 0f;
        }

        /// <summary>
        /// Converts authored rolling resistance into moving drag instead of a static lock. WheelCollider brake torque
        /// has static friction at zero RPM; the full sand, snow or mud residual can otherwise exceed one wheel's launch
        /// torque and hold speed at zero. During propulsion it ramps in with speed and stays below available wheel
        /// torque. Coasting and service-brake behavior retain the full authored resistance.
        /// </summary>
        /// <summary>
        /// Rolling resistance on a wheel that gets no drive while the vehicle does (<paramref name="vehicleDrive"/> not
        /// zero): ramped in with speed like a driven wheel's, so it is drag on the move and never a static lock at
        /// rest.
        /// </summary>
        /// <summary>
        /// Rolling resistance only on a turning wheel (|rpm| at least <paramref name="minRpm"/>). Rolling resistance is
        /// drag on a rolling tyre; as brake torque on a stopped WheelCollider it is a static lock.
        /// </summary>
        internal static float ResolveRollingResistanceAtWheelRpm(float resolvedResidual, float wheelRpm, float minRpm = 5f) =>
            Mathf.Abs(wheelRpm) < minRpm ? 0f : resolvedResidual;

        internal static float ResolveRollingResistanceForUndrivenWheel(
            float resolvedResidual, float wheelDrive, float vehicleDrive, float forwardSpeed)
        {
            if (resolvedResidual <= 0f || Mathf.Abs(wheelDrive) > 0.01f || Mathf.Abs(vehicleDrive) <= 0.01f)
            {
                return resolvedResidual;
            }

            return resolvedResidual * Mathf.InverseLerp(0.15f, 2f, Mathf.Abs(forwardSpeed));
        }

        internal static float ResolveRollingResistanceForMotion(
            float authoredResidual, float driveTorque, float forwardSpeed)
        {
            authoredResidual = Mathf.Max(0f, authoredResidual);
            if (authoredResidual <= 0f || Mathf.Abs(driveTorque) <= 0.01f)
            {
                return authoredResidual;
            }

            var motionBlend = Mathf.InverseLerp(0.15f, 2f, Mathf.Abs(forwardSpeed));
            var propulsionBudget = Mathf.Abs(driveTorque) * 0.8f * motionBlend;
            return Mathf.Min(authoredResidual, propulsionBudget);
        }
        private void ApplyLaunchAssistIfNeeded()
        {
            if (!wasGroundedLastFixedUpdate || IsGrounded)
            {
                return;
            }

            if (lastGroundedSurfaceCategory != VehicleSurfaceCategory.Launchable)
            {
                return;
            }

            var planarSpeed = Vector3.ProjectOnPlane(body.GetLinearVelocity(), Vector3.up).magnitude;

            if (planarSpeed < launchAssistMinSpeed || launchAssistVelocityBoost <= 0f)
            {
                return;
            }

            var launchDirection = lastGroundedSurfaceNormal.sqrMagnitude > 0.001f
                ? Vector3.Slerp(Vector3.up, lastGroundedSurfaceNormal.normalized, 0.35f).normalized
                : Vector3.up;

            body.AddForce(launchDirection * launchAssistVelocityBoost, ForceMode.VelocityChange);
        }

        private float GetSurfaceDownforceMultiplier(VehicleSurfaceCategory category)
        {
            return category switch
            {
                VehicleSurfaceCategory.Launchable => launchableDownforceMultiplier,
                VehicleSurfaceCategory.SoftBlocker => softBlockerDownforceMultiplier,
                VehicleSurfaceCategory.Traversable => traversableDownforceMultiplier,
                _ => 1f
            };
        }

        private static int GetSurfacePriority(VehicleSurfaceCategory category)
        {
            return category switch
            {
                VehicleSurfaceCategory.Launchable => 4,
                VehicleSurfaceCategory.Traversable => 3,
                VehicleSurfaceCategory.SoftBlocker => 2,
                VehicleSurfaceCategory.HardBlocker => 1,
                VehicleSurfaceCategory.Hazard => 0,
                _ => -1
            };
        }

        // ---- Rigidbody authority and physics setup findings (08/09) ----

        /// <summary>The PRODUCT DEFAULT properties this motor leaves as authored on the components.</summary>
        public VehicleRigidbodyUserAuthored UserAuthoredRigidbody => userAuthoredRigidbody;

        private bool MotorWrites(VehicleRigidbodyProperty property) =>
            VehicleRigidbodyAuthorityModel.MotorWrites(property, userAuthoredRigidbody);

        /// <summary>
        /// One row per property ApplyChassisSetup writes, with its authority, its source, the value authored on the
        /// component and the value the motor applies. After Awake the authored value is the one captured just before
        /// the setup, so a replaced value stays visible. Never writes anything.
        /// </summary>
        public IReadOnlyList<VehicleRigidbodyAuthorityEntry> GetRigidbodyAuthority()
        {
            var rigidbody = body != null ? body : GetComponent<Rigidbody>();
            // The chassis collider is read from the field only, as ApplyChassisSetup writes it: without one, no material is written.
            var collider = chassisCollider;
            var authored = _chassisSetupApplied ? _authoredBeforeSetup : AuthoredChassisState.Capture(rigidbody, collider);
            var chassis = combatVehicle != null ? combatVehicle : GetComponent<MidgardDriveVehicle>();
            var definition = chassis != null ? chassis.Definition : null;

            var entries = new List<VehicleRigidbodyAuthorityEntry>(VehicleRigidbodyAuthorityModel.AllProperties.Count);
            foreach (var property in VehicleRigidbodyAuthorityModel.AllProperties)
            {
                var authority = VehicleRigidbodyAuthorityModel.Classify(property, userAuthoredRigidbody);
                DescribeAppliedValue(property, authority, authored, definition, out var applied, out var replaces);
                entries.Add(new VehicleRigidbodyAuthorityEntry(property, authority,
                    VehicleRigidbodyAuthorityModel.DescribeSource(property, authority),
                    authored.Describe(property), applied, replaces));
            }

            return entries;
        }

        private void DescribeAppliedValue(VehicleRigidbodyProperty property, VehicleRigidbodyAuthority authority,
            AuthoredChassisState authored, VehicleDefinition definition, out string applied, out bool replaces)
        {
            if (authority == VehicleRigidbodyAuthority.UserAuthored)
            {
                applied = authored.Describe(property);
                replaces = false;
                return;
            }

            switch (property)
            {
                case VehicleRigidbodyProperty.Mass:
                    applied = definition != null ? FormatFloat(definition.Mass) : "(no VehicleDefinition)";
                    replaces = authored.HasBody && definition != null && !Mathf.Approximately(authored.Mass, definition.Mass);
                    return;
                case VehicleRigidbodyProperty.Drag:
                    applied = FormatFloat(0f);
                    replaces = authored.HasBody && !Mathf.Approximately(authored.Drag, 0f);
                    return;
                case VehicleRigidbodyProperty.AngularDrag:
                    applied = FormatFloat(angularDrag);
                    replaces = authored.HasBody && !Mathf.Approximately(authored.AngularDrag, angularDrag);
                    return;
                case VehicleRigidbodyProperty.Interpolation:
                    applied = RigidbodyInterpolation.Interpolate.ToString();
                    replaces = authored.HasBody && authored.Interpolation != RigidbodyInterpolation.Interpolate;
                    return;
                case VehicleRigidbodyProperty.CollisionDetectionMode:
                    applied = CollisionDetectionMode.ContinuousDynamic.ToString();
                    replaces = authored.HasBody && authored.CollisionDetectionMode != CollisionDetectionMode.ContinuousDynamic;
                    return;
                case VehicleRigidbodyProperty.Constraints:
                    applied = RigidbodyConstraints.None.ToString();
                    replaces = authored.HasBody && authored.Constraints != RigidbodyConstraints.None;
                    return;
                case VehicleRigidbodyProperty.CenterOfMass:
                    applied = FormatVector(centerOfMass);
                    replaces = authored.HasBody && (authored.CenterOfMass - centerOfMass).sqrMagnitude > 1e-8f;
                    return;
                case VehicleRigidbodyProperty.ChassisPhysicMaterial:
                    applied = authored.HasCollider
                        ? "WheelChassisLowFriction (friction " + FormatFloat(chassisSurfaceFriction) + ", Minimum, bounciness 0)"
                        : "(no chassis collider)";
                    replaces = authored.HasCollider && authored.Material != null;
                    return;
                default:
                    applied = string.Empty;
                    replaces = false;
                    return;
            }
        }

        /// <summary>
        /// Appends every physics setup finding of this vehicle — axle model, replaced Rigidbody values, suspension
        /// ceiling and physics environment. Never changes anything.
        /// </summary>
        public void CollectPhysicsIssues(List<VehiclePhysicsIssue> issues)
        {
            if (issues == null) return;
            CollectAxleIssues(issues);
            CollectRigidbodyIssues(issues);
            CollectSuspensionCeilingIssues(issues);
            VehiclePhysicsEnvironment.EvaluateCurrent(issues, this);
        }

        private VehicleWheelBinding[] GetWheelsForInspection() =>
            wheels != null && wheels.Length > 0 ? wheels : GetComponentsInChildren<VehicleWheelBinding>(true);

        private void CollectAxleIssues(List<VehiclePhysicsIssue> issues)
        {
            var bindings = GetWheelsForInspection();
            int frontCount = 0, rearCount = 0;
            bool frontSteers = false, rearSteers = false;
            int frontLeft = 0, frontRight = 0, rearLeft = 0, rearRight = 0;

            for (var index = 0; index < bindings.Length; index++)
            {
                var wheel = bindings[index];
                if (wheel == null) continue;

                float localZ = GetWheelLocalZ(wheel);
                var axle = VehicleAxleModel.Resolve(wheel.Axle, localZ);
                bool isFront = axle == VehicleAxle.Front;
                var anchor = wheel.WheelCollider != null ? wheel.WheelCollider.transform : wheel.transform;
                bool isLeft = transform.InverseTransformPoint(anchor.position).x < 0f;

                if (isFront) { frontCount++; if (isLeft) frontLeft++; else frontRight++; }
                else { rearCount++; if (isLeft) rearLeft++; else rearRight++; }
                if (wheel.CanSteer) { if (isFront) frontSteers = true; else rearSteers = true; }

                if (VehicleAxleModel.IsPositionAmbiguous(wheel.Axle, localZ))
                {
                    issues.Add(new VehiclePhysicsIssue(VehiclePhysicsIssueCode.AxleAmbiguousWheelPosition,
                        VehiclePhysicsIssueSeverity.Warning,
                        $"Wheel '{wheel.name}' sits on the chassis centre plane (local z {FormatFloat(localZ)}); its axle " +
                        $"resolves to {axle}. Set its axle explicitly.", wheel));
                }

                if (VehicleAxleModel.DisagreesWithPosition(wheel.Axle, localZ))
                {
                    issues.Add(new VehiclePhysicsIssue(VehiclePhysicsIssueCode.AuthoredAxleDisagreesWithPosition,
                        VehiclePhysicsIssueSeverity.Info,
                        $"Wheel '{wheel.name}' is authored on the {wheel.Axle} axle but sits on the other half of the chassis " +
                        $"(local z {FormatFloat(localZ)}). The authored axle is used.", wheel));
                }

                if (isFront && !wheel.CanSteer)
                {
                    issues.Add(new VehiclePhysicsIssue(VehiclePhysicsIssueCode.NonSteeringFrontWheel,
                        VehiclePhysicsIssueSeverity.Info,
                        $"Wheel '{wheel.name}' does not steer and is on the front axle: handbrake, drift and mass share treat " +
                        "it as a front wheel.", wheel));
                }

                if (!isFront && wheel.CanSteer)
                {
                    issues.Add(new VehiclePhysicsIssue(VehiclePhysicsIssueCode.SteeringRearWheel,
                        VehiclePhysicsIssueSeverity.Info,
                        $"Wheel '{wheel.name}' steers on the rear axle: it turns against the steer command (counter-phase) " +
                        "and takes the rear handbrake and drift.", wheel));
                }
            }

            if (frontCount == 0 && rearCount > 0)
            {
                issues.Add(new VehiclePhysicsIssue(VehiclePhysicsIssueCode.AxleWithoutFrontWheels,
                    VehiclePhysicsIssueSeverity.Warning,
                    "No wheel is on the front axle. Check the chassis pivot and forward axis (+Z), or set the wheel axles.",
                    this));
            }

            if (rearCount == 0 && frontCount > 0)
            {
                issues.Add(new VehiclePhysicsIssue(VehiclePhysicsIssueCode.AxleWithoutRearWheels,
                    VehiclePhysicsIssueSeverity.Warning,
                    "No wheel is on the rear axle. Check the chassis pivot and forward axis (+Z), or set the wheel axles.",
                    this));
            }

            if (rearSteers && !frontSteers)
            {
                issues.Add(new VehiclePhysicsIssue(VehiclePhysicsIssueCode.SteeringOnlyOnRearAxle,
                    VehiclePhysicsIssueSeverity.Warning,
                    "Only rear-axle wheels steer. That is rear steering; if the model faces -Z instead, rotate it so " +
                    "forward is +Z (the motor drives along transform.forward).", this));
            }

            if (antiRollStiffness > 0f)
            {
                if (frontCount > 0 && (frontLeft != 1 || frontRight != 1))
                {
                    issues.Add(new VehiclePhysicsIssue(VehiclePhysicsIssueCode.AntiRollAxleUnpaired,
                        VehiclePhysicsIssueSeverity.Warning,
                        $"The front axle has {frontLeft} left and {frontRight} right wheels; the anti-roll bar pairs exactly " +
                        "one of each and skips or overwrites the rest.", this));
                }

                if (rearCount > 0 && (rearLeft != 1 || rearRight != 1))
                {
                    issues.Add(new VehiclePhysicsIssue(VehiclePhysicsIssueCode.AntiRollAxleUnpaired,
                        VehiclePhysicsIssueSeverity.Warning,
                        $"The rear axle has {rearLeft} left and {rearRight} right wheels; the anti-roll bar pairs exactly " +
                        "one of each and skips or overwrites the rest.", this));
                }
            }
        }

        private void CollectRigidbodyIssues(List<VehiclePhysicsIssue> issues)
        {
            var entries = GetRigidbodyAuthority();
            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];
                if (!entry.ReplacesAuthoredValue) continue;
                issues.Add(new VehiclePhysicsIssue(VehiclePhysicsIssueCode.RigidbodyValueReplaced,
                    VehiclePhysicsIssueSeverity.Info,
                    $"{entry.Property}: the authored {entry.AuthoredValue} is replaced at runtime by {entry.AppliedValue}, " +
                    $"set by {entry.Source}.", this));
            }
        }

        private void CollectSuspensionCeilingIssues(List<VehiclePhysicsIssue> issues)
        {
            if (!suspensionProfileEnabled) return;
            float ceilingHz = VehiclePhysicsEnvironment.CurrentMaxStableSuspensionFrequencyHz;
            AddCeilingIssueIfAbove(issues, "front axle", frontAxleSuspension.frequencyHz, ceilingHz, this);
            AddCeilingIssueIfAbove(issues, "rear axle", rearAxleSuspension.frequencyHz, ceilingHz, this);

            var bindings = GetWheelsForInspection();
            for (var index = 0; index < bindings.Length; index++)
            {
                var wheel = bindings[index];
                if (wheel == null || !wheel.TryGetSuspensionOverride(out var wheelOverride)) continue;
                AddCeilingIssueIfAbove(issues, $"wheel '{wheel.name}' override", wheelOverride.frequencyHz, ceilingHz, wheel);
            }
        }

        private static void AddCeilingIssueIfAbove(List<VehiclePhysicsIssue> issues, string label, float frequencyHz,
            float ceilingHz, UnityEngine.Object context)
        {
            if (frequencyHz <= ceilingHz) return;
            issues.Add(new VehiclePhysicsIssue(VehiclePhysicsIssueCode.SuspensionFrequencyAboveTimestepCeiling,
                VehiclePhysicsIssueSeverity.Warning,
                $"The {label} suspension frequency {FormatFloat(frequencyHz)} Hz exceeds the ~{FormatFloat(ceilingHz)} Hz " +
                $"stability ceiling of the {FormatFloat(Time.fixedDeltaTime)} s fixed timestep; the spring may explode.",
                context));
        }

        private static string FormatFloat(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        private static string FormatVector(Vector3 value) =>
            "(" + FormatFloat(value.x) + ", " + FormatFloat(value.y) + ", " + FormatFloat(value.z) + ")";

        // The authored Rigidbody/Collider values the setup reads before it writes.
        private struct AuthoredChassisState
        {
            public bool HasBody;
            public float Mass;
            public float Drag;
            public float AngularDrag;
            public RigidbodyInterpolation Interpolation;
            public CollisionDetectionMode CollisionDetectionMode;
            public RigidbodyConstraints Constraints;
            public Vector3 CenterOfMass;
            public bool HasCollider;
            public CompatPhysicsMaterial Material;

            public static AuthoredChassisState Capture(Rigidbody rigidbody, Collider collider)
            {
                var state = new AuthoredChassisState();
                if (rigidbody != null)
                {
                    state.HasBody = true;
                    state.Mass = rigidbody.mass;
                    state.Drag = rigidbody.GetLinearDamping();
                    state.AngularDrag = rigidbody.GetAngularDamping();
                    state.Interpolation = rigidbody.interpolation;
                    state.CollisionDetectionMode = rigidbody.collisionDetectionMode;
                    state.Constraints = rigidbody.constraints;
                    state.CenterOfMass = rigidbody.centerOfMass;
                }

                if (collider != null)
                {
                    state.HasCollider = true;
                    state.Material = collider.sharedMaterial;
                }

                return state;
            }

            public string Describe(VehicleRigidbodyProperty property)
            {
                if (property == VehicleRigidbodyProperty.ChassisPhysicMaterial)
                {
                    if (!HasCollider) return "(no chassis collider)";
                    return Material != null ? Material.name : "(none)";
                }

                if (!HasBody) return "(no Rigidbody)";
                switch (property)
                {
                    case VehicleRigidbodyProperty.Mass:
                        return FormatFloat(Mass);
                    case VehicleRigidbodyProperty.Drag:
                        return FormatFloat(Drag);
                    case VehicleRigidbodyProperty.AngularDrag:
                        return FormatFloat(AngularDrag);
                    case VehicleRigidbodyProperty.Interpolation:
                        return Interpolation.ToString();
                    case VehicleRigidbodyProperty.CollisionDetectionMode:
                        return CollisionDetectionMode.ToString();
                    case VehicleRigidbodyProperty.Constraints:
                        return Constraints.ToString();
                    case VehicleRigidbodyProperty.CenterOfMass:
                        return FormatVector(CenterOfMass);
                    case VehicleRigidbodyProperty.ChassisPhysicMaterial:
                        return Material != null ? Material.name : "(none)";
                    default:
                        return string.Empty;
                }
            }
        }

        private IEnumerator RecoverRoutine()
        {
            isRecovering = true;
            currentInput = VehicleMotorInput.Zero;
            bufferedInput = VehicleMotorInput.Zero;
            ApplyWheelTorques(0f, 0f, 0f);

            var startPosition = body.position;
            var startRotation = body.rotation;
            var targetRotation = GetRecoverTargetRotation();
            var targetPosition = GetRecoverTargetPosition(startPosition);
            var previousKinematic = body.isKinematic;

            body.SetLinearVelocity(Vector3.zero);
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;

            var elapsed = 0f;

            while (elapsed < recoverTransitionDuration)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(elapsed / recoverTransitionDuration);
                var easedT = Mathf.SmoothStep(0f, 1f, t);

                body.position = Vector3.Lerp(startPosition, targetPosition, easedT);
                body.rotation = Quaternion.Slerp(startRotation, targetRotation, easedT);
                yield return null;
            }

            body.position = targetPosition;
            body.rotation = targetRotation;
            body.isKinematic = previousKinematic;
            body.SetLinearVelocity(Vector3.zero);
            body.angularVelocity = Vector3.zero;
            UpdateCurrentSpeed();
            isRecovering = false;
        }

        private Quaternion GetRecoverTargetRotation()
        {
            var planarForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);

            if (planarForward.sqrMagnitude < 0.001f)
            {
                planarForward = Vector3.ProjectOnPlane(transform.right, Vector3.up);
            }

            if (planarForward.sqrMagnitude < 0.001f)
            {
                planarForward = Vector3.forward;
            }

            return Quaternion.LookRotation(planarForward.normalized, Vector3.up);
        }

        private Vector3 GetRecoverTargetPosition(Vector3 startPosition)
        {
            var clearance = recoverLiftHeight;

            if (chassisCollider != null)
            {
                clearance += chassisCollider.bounds.extents.y * 0.4f;
            }

            return startPosition + Vector3.up * clearance;
        }
    }
}
