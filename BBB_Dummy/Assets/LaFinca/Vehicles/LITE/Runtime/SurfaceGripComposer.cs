using UnityEngine;

namespace LaFinca.Vehicles
{
    /// <summary>
    /// Single composer for the runtime <see cref="WheelCollider.sidewaysFriction.stiffness"/>. Two runtime paths want
    /// to modulate lateral grip — <c>ApplyAIGripMultiplier</c> and the new drift/handbrake path (only lowers). Writing
    /// the same WheelCollider field from two places silently clobbers; this pure function is the only place either path
    /// is allowed to combine its multiplier with the authoring baseline.
    /// </summary>
    internal static class SurfaceGripComposer
    {
        /// <summary>
        /// Compose the four sources of lateral stiffness into one wheel-friction stiffness.
        /// </summary>
        /// <param name="authoringStiffness">Prefab-authored baseline (<c>sidewaysFrictionStiffness</c>).</param>
        /// <param name="aiMultiplier">Path — clamped to only raise (AI handling).</param>
        /// <param name="surfaceMultiplier"> Surface profile multiplier (0–1 lowers, 1 = neutral).</param>
        /// <param name="driftMultiplier"> Handbrake/drift multiplier (0–1 lowers, 1 = neutral).</param>
        /// <returns>The single stiffness value to write to <c>WheelCollider.sidewaysFriction.stiffness</c>.</returns>
        public static float Compose(float authoringStiffness, float aiMultiplier,
            float surfaceMultiplier, float driftMultiplier)
        {
            return authoringStiffness
                * Mathf.Max(1f, aiMultiplier)
                * Mathf.Clamp01(surfaceMultiplier)
                * Mathf.Clamp01(driftMultiplier);
        }

        /// <summary>
        /// Compose the whole lateral <see cref="WheelFrictionCurve"/>, not just its stiffness. <see cref="Compose"/>
        /// above scales stiffness, which multiplies the entire curve uniformly — peak force drops but the shape
        /// survives, so the tyre snaps back to grip the moment slip falls. That is why 's "reduced rear grip" never
        /// felt like a drift. Here <paramref name="driftAmount"/> also walks the slip points toward the profile's
        /// breakaway targets, so the tyre holds, lets go, and stays let go. At <paramref name="driftAmount"/> == 0 the
        /// authored curve is returned untouched apart from the AI/surface stiffness multipliers — the parity invariant
        /// that lets a vehicle with no drift profile behave exactly as it did before.
        /// </summary>
        /// <param name="authored">The prefab-authored baseline curve.</param>
        /// <param name="aiMultiplier">Path — clamped to only raise.</param>
        /// <param name="surfaceMultiplier"> Surface profile multiplier (0–1 lowers).</param>
        /// <param name="driftAmount">0 = gripping, 1 = fully drifting.</param>
        /// <param name="blend">The profile's breakaway targets.</param>
        /// <summary>
        /// The authored lateral curve reshaped by the surface under the wheel. <paramref name="slipScale"/> moves the
        /// grip peak and the slide point to a larger slip (loose ground grips best at a wide slip angle);
        /// <paramref name="falloffScale"/> scales the drop from the peak to the slide (under 1 the grip falls off
        /// gently, so a slide holds). (1, 1) returns the authored curve unchanged.
        /// </summary>
        public static WheelFrictionCurve ShapeForSurface(WheelFrictionCurve authored, float slipScale, float falloffScale)
        {
            if (slipScale == 1f && falloffScale == 1f) return authored;
            float scale = Mathf.Max(0.25f, slipScale);
            var shaped = authored;
            shaped.extremumSlip = authored.extremumSlip * scale;
            shaped.asymptoteSlip = authored.asymptoteSlip * scale;
            shaped.asymptoteValue = Mathf.Max(0f,
                authored.extremumValue - (authored.extremumValue - authored.asymptoteValue) * Mathf.Max(0f, falloffScale));
            if (shaped.asymptoteSlip <= shaped.extremumSlip) shaped.asymptoteSlip = shaped.extremumSlip + 0.01f;
            return shaped;
        }

        public static WheelFrictionCurve ComposeSideways(WheelFrictionCurve authored,
            float aiMultiplier, float surfaceMultiplier, float driftAmount,
            VehicleDriftBlend blend)
        {
            float drift = Mathf.Clamp01(driftAmount);
            float stiffnessDrift = Mathf.Lerp(1f, blend.GripFloor, drift);

            var composed = authored;
            composed.stiffness = Compose(
                authored.stiffness, aiMultiplier, surfaceMultiplier, stiffnessDrift);

            if (drift <= 0f) return composed;

            composed.extremumSlip = Mathf.Lerp(authored.extremumSlip, blend.ExtremumSlip, drift);
            composed.asymptoteSlip = Mathf.Lerp(authored.asymptoteSlip, blend.AsymptoteSlip, drift);
            composed.asymptoteValue = Mathf.Lerp(
                authored.asymptoteValue, blend.AsymptoteValue, drift);

            // Guard the ordering even when the authored curve is itself degenerate: an asymptote
            // at or before the extremum leaves no sliding region and the drift silently vanishes.
            if (composed.asymptoteSlip <= composed.extremumSlip)
                composed.asymptoteSlip = composed.extremumSlip + 0.01f;

            return composed;
        }
    }
}