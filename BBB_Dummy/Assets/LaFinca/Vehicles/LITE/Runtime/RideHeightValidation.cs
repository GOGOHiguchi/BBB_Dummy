using UnityEngine;

namespace LaFinca.Vehicles
{
    /// <summary>
    /// Pure geometry sanity check for authored ride height, promoting the manual audit from item 12 into a permanent
    /// OnValidate guard-rail. Two failure modes: the wheel never actually reaches the ground at its authored rest
    /// position (spring too soft/short for the mount height), or the tyre radius alone pokes through the floor even
    /// fully compressed (chassis-scrape authoring error).
    /// </summary>
    public static class RideHeightValidation
    {
        public readonly struct Result
        {
            public Result(bool wheelReachesGroundAtRest, bool wheelClearsMountAtFullCompression)
            {
                WheelReachesGroundAtRest = wheelReachesGroundAtRest;
                WheelClearsMountAtFullCompression = wheelClearsMountAtFullCompression;
            }

            public bool WheelReachesGroundAtRest { get; }
            public bool WheelClearsMountAtFullCompression { get; }
            public bool IsValid => WheelReachesGroundAtRest && WheelClearsMountAtFullCompression;
        }

        /// <param name="wheelMountHeight">Height of the WheelCollider's local mount point above the ground plane.</param>
        public static Result Evaluate(
            float wheelMountHeight, float radius, float suspensionDistance, float targetPosition)
        {
            var clampedTarget = Mathf.Clamp01(targetPosition);
            var clampedRadius = Mathf.Max(0f, radius);
            var clampedTravel = Mathf.Max(0f, suspensionDistance);

            // WheelCollider convention: travel 0 = fully extended (wheel center sits
            // suspensionDistance below the mount); travel 1 = fully compressed (wheel center
            // coincides with the mount).
            var restWheelCenterY = wheelMountHeight - clampedTravel * (1f - clampedTarget);
            var restWheelBottomY = restWheelCenterY - clampedRadius;

            var wheelClearsMountAtFullCompression = wheelMountHeight - clampedRadius >= 0f;

            return new Result(
                wheelReachesGroundAtRest: restWheelBottomY <= 0f,
                wheelClearsMountAtFullCompression: wheelClearsMountAtFullCompression);
        }
    }
}
