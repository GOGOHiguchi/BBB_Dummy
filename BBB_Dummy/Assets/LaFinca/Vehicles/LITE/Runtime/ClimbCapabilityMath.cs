using UnityEngine;

namespace LaFinca.Vehicles
{
    // Pure climb-capability math. Two independent authorities -- torque-limited angle (how steep the driveline can push
    // against gravity) and grip-limited angle (the classic angle-of-repose bound before the tyre breaks traction) --
    // combined as the tighter of the two, exactly like the design doc's T_subida = m*g*sin(theta)*r / theta_torque =
    // asin(T/(m*g*r)) / theta_grip = atan(mu) chain. Callers pass every value in: no ScriptableObject or component read
    // here.
    public static class ClimbCapabilityMath
    {
        // Matches Physics.gravity.magnitude at Unity's default gravity; callers on a live scene
        // should still pass Physics.gravity.magnitude explicitly rather than rely on this default,
        // which exists only so EditMode tests have an obvious, documented constant to assert against.
        internal const float DefaultGravityMagnitude = 9.81f;

        public static float TorqueRequiredToClimbAtAngle(
            float massKg, float wheelRadiusMeters, float angleDegrees, float gravityMagnitude = DefaultGravityMagnitude)
        {
            return massKg * gravityMagnitude * Mathf.Sin(angleDegrees * Mathf.Deg2Rad) * wheelRadiusMeters;
        }

        // Theta_torque = asin(T_available / (m*g*r)). A ratio >= 1 means the driveline can, in principle, sustain any
        // angle up to a vertical face (asin domain-clamped to 90 deg) rather than throwing or silently wrapping.
        public static float MaxAngleFromTorqueDegrees(
            float availableTorque, float massKg, float wheelRadiusMeters, float gravityMagnitude = DefaultGravityMagnitude)
        {
            if (massKg <= 0f || wheelRadiusMeters <= 0f || gravityMagnitude <= 0f) return 0f;
            var ratio = availableTorque / (massKg * gravityMagnitude * wheelRadiusMeters);
            return Mathf.Asin(Mathf.Clamp01(ratio)) * Mathf.Rad2Deg;
        }

        // Theta_grip = atan(mu) -- the classic angle of repose. A non-positive friction coefficient can climb nothing.
        public static float MaxAngleFromGripDegrees(float frictionCoefficient)
        {
            return Mathf.Atan(Mathf.Max(0f, frictionCoefficient)) * Mathf.Rad2Deg;
        }

        // Theta_max = min(theta_torque, theta_grip). Whichever authority is tighter wins; a vehicle with plenty of
        // torque but bald tyres is still grip-limited, and vice versa.
        public static float MaxClimbAngleDegrees(
            float availableTorque, float massKg, float wheelRadiusMeters, float frictionCoefficient,
            float gravityMagnitude = DefaultGravityMagnitude)
        {
            var torqueLimit = MaxAngleFromTorqueDegrees(availableTorque, massKg, wheelRadiusMeters, gravityMagnitude);
            var gripLimit = MaxAngleFromGripDegrees(frictionCoefficient);
            return Mathf.Min(torqueLimit, gripLimit);
        }

        // Climb assist granted by the terrain's slope band instead of its authored VehicleSurfaceCategory, so geometry
        // nobody explicitly tagged Traversable/Launchable (e.g. a Terrain floor authored as
        // VehicleSurfaceCategory.None) still gets assist purely from its measured steepness. GentleRamp mirrors the old
        // Traversable-category assist; Ramp/SteepRamp mirror the old Launchable-category assist (the steeper tier);
        // Flat/NonDriveable/Wall get no assist -- flat ground never needed it, and NonDriveable/Wall are past the point
        // assist is meant to help with.
        public static float ResolveBandTorqueMultiplier(
            SlopeBand band, float traversableMultiplier, float launchableMultiplier)
        {
            switch (band)
            {
                case SlopeBand.GentleRamp:
                    return traversableMultiplier;
                case SlopeBand.Ramp:
                case SlopeBand.SteepRamp:
                    return launchableMultiplier;
                default:
                    return 1f;
            }
        }
    }
}
