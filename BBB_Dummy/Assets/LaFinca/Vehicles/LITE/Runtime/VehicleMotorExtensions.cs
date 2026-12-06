using System.Collections.Generic;

namespace LaFinca.Vehicles
{
    // The extension points of the Wheel Collider Vehicle Motor. The PRO tier plugs its modules in through them (grip by
    // material, advanced suspension, per-wheel suspension override); any add-on may implement them too. Each is a small
    // interface that never grows: a new need is a new interface beside it. Discovery: the motor reads the components on
    // its own GameObject (or, for the wheel override, on the wheel's) when it wakes up, and again when
    // RefreshExtensions is called. Without them the motor runs exactly as the LITE product: asphalt grip on every
    // surface and the suspension authored once at start-up. Nothing is logged at runtime for a missing extension (it is
    // optional by definition); the Inspector reports what the vehicle has.

    /// <summary>
    /// Grip, rolling resistance, top speed and downforce from the ground under each wheel. One per vehicle, on the motor's
    /// GameObject. Called once per physics step, after the motor resolved the surface categories and before steering.
    /// </summary>
    public interface IVehicleSurfaceResponse
    {
        /// <summary>Resolves this step's surface under every wheel and applies the per-wheel grip.</summary>
        /// <param name="wheels">The motor's wheels, in its order; an entry may be null.</param>
        /// <param name="deltaTime">The physics step, in seconds.</param>
        void ResolveSurfaces(IReadOnlyList<VehicleWheelBinding> wheels, float deltaTime);

        /// <summary>Multiplier of the definition's top speed (1 = unchanged).</summary>
        float MaxSpeedMultiplier { get; }

        /// <summary>Multiplier of the motor's extra downforce (1 = unchanged).</summary>
        float DownforceMultiplier { get; }

        /// <summary>Longitudinal grip authority reported to braking estimates (1 = asphalt).</summary>
        float BrakingAuthority { get; }

        /// <summary>The dominant surface as an id and scalars; <see cref="VehicleSurfaceProfileSnapshot.Neutral"/> on asphalt.</summary>
        VehicleSurfaceProfileSnapshot Snapshot { get; }

        /// <summary>Residual brake torque of one wheel from the surface under it, in N·m (0 = none).</summary>
        float GetRollingResistanceTorque(int wheelIndex);
    }

    /// <summary>
    /// Suspension behaviour layered on the axle profiles while driving. One per vehicle, on the motor's GameObject.
    /// </summary>
    public interface IVehicleSuspensionStep
    {
        /// <summary>Called each physics step right after the grounded state is updated, before the surfaces are read.</summary>
        void BeforeSurfaceStep(WheelColliderVehicleMotor motor, float deltaTime);

        /// <summary>Called each physics step after the downforce and the anti-roll bar have pushed the body.</summary>
        void AfterChassisForces(WheelColliderVehicleMotor motor, float deltaTime);
    }

    /// <summary>
    /// A wheel whose suspension diverges from its axle profile. On the wheel's GameObject, next to its
    /// <see cref="VehicleWheelBinding"/>. Read only while the motor's axle profiles are on.
    /// </summary>
    public interface IVehicleWheelSuspensionOverride
    {
        /// <summary>True, with this wheel's own profile, when the override is on.</summary>
        bool TryGetSuspensionOverride(out AxleSuspensionProfile profile);
    }

    /// <summary>
    /// The spring, damper and travel the motor derives for one wheel from its axle profile (or the wheel's override),
    /// as written onto the wheel at start-up. read by suspension steps that scale them at runtime.
    /// </summary>
    public readonly struct VehicleWheelSuspensionSettings
    {
        public VehicleWheelSuspensionSettings(float spring, float damper, float travelDistance, float targetPosition,
            float forceAppPointDistance, float wheelDampingRate)
        {
            Spring = spring;
            Damper = damper;
            TravelDistance = travelDistance;
            TargetPosition = targetPosition;
            ForceAppPointDistance = forceAppPointDistance;
            WheelDampingRate = wheelDampingRate;
        }

        public float Spring { get; }
        public float Damper { get; }
        public float TravelDistance { get; }
        public float TargetPosition { get; }
        public float ForceAppPointDistance { get; }
        public float WheelDampingRate { get; }
    }
}
