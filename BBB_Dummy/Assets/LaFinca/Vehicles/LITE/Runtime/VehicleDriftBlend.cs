using UnityEngine;

namespace LaFinca.Vehicles
{
    // The wheel's grip composer (SurfaceGripComposer.ComposeSideways) and the handbrake path of the LITE motor use it,
    // so it stays in the Core.
    /// <summary>
    /// The curve-shaping half of a drift, as a plain value. This is what
    /// <see cref="SurfaceGripComposer.ComposeSideways"/> needs and nothing more — the composer must stay a pure
    /// function over numbers, with no ScriptableObject reference and no knowledge of brake torque or speed floors.
    /// </summary>
    public readonly struct VehicleDriftBlend
    {
        /// <summary>Stiffness multiplier at full drift (1 = no change).</summary>
        public readonly float GripFloor;

        /// <summary>Slip at which the tyre reaches peak grip. Higher = holds longer before letting go.</summary>
        public readonly float ExtremumSlip;

        /// <summary>Slip at which the tyre settles into its sliding value.</summary>
        public readonly float AsymptoteSlip;

        /// <summary>Grip retained once sliding. Lower = the slide sustains itself (the breakaway).</summary>
        public readonly float AsymptoteValue;

        public VehicleDriftBlend(float gripFloor, float extremumSlip, float asymptoteSlip,
            float asymptoteValue)
        {
            GripFloor = Mathf.Clamp01(gripFloor);
            ExtremumSlip = Mathf.Max(0.01f, extremumSlip);
            AsymptoteSlip = Mathf.Max(ExtremumSlip + 0.01f, asymptoteSlip);
            AsymptoteValue = Mathf.Clamp01(asymptoteValue);
        }

        /// <summary>
        /// Pre- behaviour: grip is scaled but the curve shape is untouched. This is what a vehicle with no drift
        /// profile gets, and it reproduces exactly what shipped before — a slippery tyre rather than a drifting one.
        /// </summary>
        internal static VehicleDriftBlend StiffnessOnly(float gripFloor) =>
            new(gripFloor, 0.2f, 0.5f, 0.75f);
    }
}
