using UnityEngine;

namespace LaFinca.Vehicles
{
    /// <summary>
    /// Pure derivation between designer-facing ride authoring (frequency in Hz + damping ratio ζ) and the raw N/m
    /// spring/damper values WheelCollider actually consumes.
    /// </summary>
    public static class SuspensionMath
    {
        /// <summary>
        /// Derives (spring, damper) from a per-wheel mass and the authored ride frequency/damping
        /// ratio. Degenerate inputs (non-positive mass or frequency) return (0, 0) rather than
        /// NaN/Infinity -- a silent zero-stiffness spring reads immediately as "not authored" in
        /// the inspector and in RideHeightValidation, instead of corrupting downstream physics.
        /// </summary>
        public static void DeriveSpringDamper(
            float massPerWheel, float frequencyHz, float dampingRatio,
            out float spring, out float damper)
        {
            if (massPerWheel <= 0f || frequencyHz <= 0f)
            {
                spring = 0f;
                damper = 0f;
                return;
            }

            var omega = 2f * Mathf.PI * frequencyHz;
            spring = massPerWheel * omega * omega;
            damper = 2f * Mathf.Max(0f, dampingRatio) * Mathf.Sqrt(spring * massPerWheel);
        }

        /// <summary>
        /// Inverse of <see cref="DeriveSpringDamper"/> -- recovers the equivalent (Hz, ζ) an existing raw (spring,
        /// damper) pair represents, for migrating older prefabs or inspecting the effective ride of a wheel with a
        /// per-wheel override. Degenerate inputs (non-positive mass or spring) return (0, 0).
        /// </summary>
        internal static void DeriveFrequencyDamping(
            float massPerWheel, float spring, float damper,
            out float frequencyHz, out float dampingRatio)
        {
            if (massPerWheel <= 0f || spring <= 0f)
            {
                frequencyHz = 0f;
                dampingRatio = 0f;
                return;
            }

            var omega = Mathf.Sqrt(spring / massPerWheel);
            frequencyHz = omega / (2f * Mathf.PI);

            var criticalDamper = 2f * Mathf.Sqrt(spring * massPerWheel);
            dampingRatio = criticalDamper > 0f ? Mathf.Max(0f, damper) / criticalDamper : 0f;
        }
    }
}
