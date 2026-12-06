using UnityEngine;

namespace LaFinca.Vehicles
{
    // The Core accepts a push from outside (a combat knockback, a crushable obstacle, a buyer's own script) as a
    // physical fact with a mandatory ceiling on the velocity change, and asks the motor not to fight it. What the push
    // MEANS (knockback resistance, which ceiling per weapon, streaks) stays with the caller.

    public enum VehicleExternalImpulseStatus
    {
        Applied = 0,
        AppliedClamped = 1,
        RejectedInvalidRequest = 2,
        RejectedNoBody = 3,
        RejectedKinematicBody = 4,
        RejectedInactive = 5
    }

    /// <summary>An impulse in N·s (world space), optionally at a point, with a mandatory |Δv| ceiling in m/s.</summary>
    public readonly struct VehicleExternalImpulse
    {
        public VehicleExternalImpulse(Vector3 impulse, float maxVelocityChange, float motorYieldSeconds = 0f)
        {
            Impulse = impulse;
            HasPoint = false;
            Point = default;
            MaxVelocityChange = maxVelocityChange;
            MotorYieldSeconds = motorYieldSeconds;
        }

        public VehicleExternalImpulse(Vector3 impulse, Vector3 point, float maxVelocityChange, float motorYieldSeconds = 0f)
        {
            Impulse = impulse;
            HasPoint = true;
            Point = point;
            MaxVelocityChange = maxVelocityChange;
            MotorYieldSeconds = motorYieldSeconds;
        }

        public Vector3 Impulse { get; }
        public bool HasPoint { get; }
        public Vector3 Point { get; }
        /// <summary>Ceiling on the velocity change in m/s. Must be finite and greater than zero.</summary>
        public float MaxVelocityChange { get; }
        /// <summary>Seconds the motor is asked not to cancel the resulting motion (0 = none).</summary>
        public float MotorYieldSeconds { get; }

        public bool IsValid =>
            IsFinite(Impulse)
            && (!HasPoint || IsFinite(Point))
            && IsFinite(MaxVelocityChange) && MaxVelocityChange > 0f
            && IsFinite(MotorYieldSeconds) && MotorYieldSeconds >= 0f;

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }

    /// <summary>What <c>MidgardDriveVehicle.ApplyExternalImpulse</c> did.</summary>
    public readonly struct VehicleExternalImpulseResult
    {
        internal VehicleExternalImpulseResult(VehicleExternalImpulseStatus status, Vector3 appliedImpulse,
            Vector3 velocityChange, bool motorYielded)
        {
            Status = status;
            AppliedImpulse = appliedImpulse;
            VelocityChange = velocityChange;
            MotorYielded = motorYielded;
        }

        public VehicleExternalImpulseStatus Status { get; }
        public Vector3 AppliedImpulse { get; }
        public Vector3 VelocityChange { get; }
        public bool MotorYielded { get; }
        public bool Applied => Status == VehicleExternalImpulseStatus.Applied || Status == VehicleExternalImpulseStatus.AppliedClamped;

        internal static VehicleExternalImpulseResult Rejected(VehicleExternalImpulseStatus status) =>
            new(status, Vector3.zero, Vector3.zero, false);
    }
}
