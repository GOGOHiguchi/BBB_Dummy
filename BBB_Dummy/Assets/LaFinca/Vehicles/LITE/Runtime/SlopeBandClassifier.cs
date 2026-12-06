using UnityEngine;

namespace LaFinca.Vehicles
{
    // Pure classification of a contact/ground normal into the six SlopeBand values from the design table. It takes the
    // threshold and hysteresis values as parameters and never reads a ScriptableObject: callers that hold a
    // SlopeThresholdDefinition pass its values in. The motor's climb assist by band uses it.
    public static class SlopeBandClassifier
    {
        // Boundary normal.y values at the design angles (5/15/30/45/60 degrees), separating
        // Flat|GentleRamp|Ramp|SteepRamp|NonDriveable|Wall in that order.
        public const float FlatBoundaryNormalY = 0.996f;   // 5 deg
        public const float GentleRampBoundaryNormalY = 0.966f;   // 15 deg
        public const float RampBoundaryNormalY = 0.866f;   // 30 deg
        public const float SteepRampBoundaryNormalY = 0.707f;   // 45 deg
        public const float NonDriveableBoundaryNormalY = 0.5f;   // 60 deg

        private static readonly float[] Boundaries =
        {
            FlatBoundaryNormalY, GentleRampBoundaryNormalY, RampBoundaryNormalY,
            SteepRampBoundaryNormalY, NonDriveableBoundaryNormalY
        };

        // Stateless classification: no previous band, so no hysteresis bias is applied. Used
        // for a one-shot sample (a single raycast with no prior frame to compare against).
        public static SlopeBand Classify(float normalY)
        {
            return Classify(normalY, SlopeBand.Flat, 0f);
        }

        // Hysteresis widens each boundary in the direction that keeps the caller in whatever
        // band it already occupied: staying in a flatter-or-equal band needs less normalY to
        // hold on (threshold - margin); entering that flatter band from a steeper one needs
        // more normalY to commit (threshold + margin). This is what prevents flicker when a
        // normal oscillates right at a rotated-box seam.
        public static SlopeBand Classify(float normalY, SlopeBand previousBand, float hysteresisMargin)
        {
            normalY = Mathf.Clamp(normalY, -1f, 1f);
            var margin = Mathf.Max(0f, hysteresisMargin);

            for (var i = 0; i < Boundaries.Length; i++)
            {
                var flatterBand = (SlopeBand)i;
                var wasFlatterOrEqual = previousBand <= flatterBand;
                var threshold = wasFlatterOrEqual ? Boundaries[i] - margin : Boundaries[i] + margin;
                if (normalY >= threshold)
                {
                    return flatterBand;
                }
            }

            return SlopeBand.Wall;
        }

        public static SlopeBand Classify(float normalY, SlopeBand previousBand, SlopeThresholdDefinition thresholds)
        {
            var margin = thresholds != null ? thresholds.HysteresisMargin : 0f;
            return Classify(normalY, previousBand, margin);
        }
    }
}
