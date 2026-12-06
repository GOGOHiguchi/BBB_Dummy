using UnityEngine;

namespace LaFinca.Vehicles
{
    // IVehicleMotor stays frozen at its 4 members; every ability beyond driving is one of these small, optional
    // interfaces. MidgardDriveVehicle asks the motor for them (TryGetMotorCapability<T>) and has a documented fallback for
    // each, so a motor that implements only IVehicleMotor still works and degrades visibly. A published interface never
    // gains a member: a new ability is a new interface.

    /// Fallback: <see cref="AggregatedWheelSlip.Empty"/>.</summary>
    public interface IVehicleWheelSlipSource
    {
        AggregatedWheelSlip GetAggregatedSlipSnapshot();
    }

    /// <summary>
    /// Surface under the wheels as neutral data. Fallback: <see cref="VehicleSurfaceProfileSnapshot.Neutral"/>,
    /// braking authority 1, and <c>MidgardDriveVehicle.SurfaceProfileChanged</c> never fires.
    /// </summary>
    public interface IVehicleSurfaceSource
    {
        VehicleSurfaceProfileSnapshot CurrentSurfaceProfileSnapshot { get; }
        float CurrentSurfaceBrakingAuthority { get; }
    }

    /// <summary>
    /// Lets an external impulse (MidgardDriveVehicle.ApplyExternalImpulse) keep its motion for a short window instead of
    /// the motor's own Stop/brake zeroing it. Fallback: the impulse is still applied; the result reports
    /// <c>MotorYielded = false</c>.
    /// </summary>
    public interface IVehicleExternalMotionYield
    {
        void YieldToExternalMotion(float seconds);
    }

    /// <summary>Self-righting after a rollover. Fallback: <see cref="TryBeginRecovery"/> is never available.</summary>
    public interface IVehicleSelfRighting
    {
        bool IsRecovering { get; }
        float UprightDotThreshold { get; }

        /// <summary>Starts a recovery when the motor allows one now; returns whether one was started.</summary>
        bool TryBeginRecovery();
    }

    /// <summary>
    /// Runtime handling assist on top of the authored tuning (the neutral name of the former AI-only seam,
    /// IAIVehicleHandlingTunable). Fallback: <c>MidgardDriveVehicle.TryApplyHandlingAssist</c> returns false.
    /// </summary>
    public interface IVehicleHandlingAssist
    {
        void SetHandlingAssist(VehicleHandlingAssist assist);
        void ClearHandlingAssist();
    }

    /// <summary>
    /// Contextual stopping-distance estimate (the neutral name of IAIContextualStoppingDistanceProvider).
    /// Fallback: the hub's kinematic estimate with <c>Reason = "fallback_no_estimator"</c>.
    /// </summary>
    public interface IVehicleStoppingEstimator
    {
        VehicleStoppingEstimate EstimateStopping(VehicleStoppingQuery query);
    }

    /// <summary>
    /// Multipliers (each at least 1) applied on top of a motor's authored handling.
    /// </summary>
    public readonly struct VehicleHandlingAssist
    {
        public VehicleHandlingAssist(float lowSpeedSteerMultiplier, float highSpeedSteerMultiplier,
            float steerResponseMultiplier, float driveTorqueMultiplier, float lateralGripMultiplier,
            float brakingMultiplier, float longitudinalGripMultiplier)
        {
            LowSpeedSteerMultiplier = Mathf.Max(1f, lowSpeedSteerMultiplier);
            HighSpeedSteerMultiplier = Mathf.Max(1f, highSpeedSteerMultiplier);
            SteerResponseMultiplier = Mathf.Max(1f, steerResponseMultiplier);
            DriveTorqueMultiplier = Mathf.Max(1f, driveTorqueMultiplier);
            LateralGripMultiplier = Mathf.Max(1f, lateralGripMultiplier);
            BrakingMultiplier = Mathf.Max(1f, brakingMultiplier);
            LongitudinalGripMultiplier = Mathf.Max(1f, longitudinalGripMultiplier);
        }

        public float LowSpeedSteerMultiplier { get; }
        public float HighSpeedSteerMultiplier { get; }
        public float SteerResponseMultiplier { get; }
        public float DriveTorqueMultiplier { get; }
        public float LateralGripMultiplier { get; }
        public float BrakingMultiplier { get; }
        public float LongitudinalGripMultiplier { get; }

        public static VehicleHandlingAssist None => new(1f, 1f, 1f, 1f, 1f, 1f, 1f);
    }

    /// <summary>Inputs of a contextual stopping estimate. Same fields and clamps as the former AIStoppingContext.</summary>
    public readonly struct VehicleStoppingQuery
    {
        public VehicleStoppingQuery(float speedMetersPerSecond, float longitudinalSpeed,
            float reactionSeconds, bool isGrounded, float secondsSinceLanding,
            float slip, float slopeDegrees, float brakingAuthority = 1f)
        {
            SpeedMetersPerSecond = Mathf.Max(0f, speedMetersPerSecond);
            LongitudinalSpeed = longitudinalSpeed;
            ReactionSeconds = Mathf.Max(0f, reactionSeconds);
            IsGrounded = isGrounded;
            SecondsSinceLanding = Mathf.Max(0f, secondsSinceLanding);
            Slip = Mathf.Max(0f, slip);
            SlopeDegrees = slopeDegrees;
            BrakingAuthority = Mathf.Clamp01(brakingAuthority);
        }

        public float SpeedMetersPerSecond { get; }
        public float LongitudinalSpeed { get; }
        public float ReactionSeconds { get; }
        public bool IsGrounded { get; }
        public float SecondsSinceLanding { get; }
        public float Slip { get; }
        public float SlopeDegrees { get; }
        public float BrakingAuthority { get; }
    }

    /// <summary>Result of a contextual stopping estimate. Same fields and clamps as the former AIStoppingEstimate.</summary>
    public readonly struct VehicleStoppingEstimate
    {
        public VehicleStoppingEstimate(float distance, float brakingAuthority, float confidence, string reason)
        {
            Distance = Mathf.Max(0f, distance);
            BrakingAuthority = Mathf.Clamp01(brakingAuthority);
            Confidence = Mathf.Clamp01(confidence);
            Reason = reason ?? string.Empty;
        }

        public float Distance { get; }
        public float BrakingAuthority { get; }
        public float Confidence { get; }
        public string Reason { get; }
    }
}
