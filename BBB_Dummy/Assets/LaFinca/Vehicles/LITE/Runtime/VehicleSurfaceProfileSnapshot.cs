namespace LaFinca.Vehicles
{
    // The motor's current body-level surface state, expressed purely as an id string plus scalars.
    public readonly struct VehicleSurfaceProfileSnapshot
    {
        public VehicleSurfaceProfileSnapshot(string profileId, float forwardGripMultiplier,
            float lateralGripMultiplier, float rollingResistanceTorque,
            float maxSpeedMultiplier, float downforceMultiplier)
        {
            ProfileId = profileId;
            ForwardGripMultiplier = forwardGripMultiplier;
            LateralGripMultiplier = lateralGripMultiplier;
            RollingResistanceTorque = rollingResistanceTorque;
            MaxSpeedMultiplier = maxSpeedMultiplier;
            DownforceMultiplier = downforceMultiplier;
        }

        // Null id + identity scalars: the unauthored asphalt baseline.
        public static VehicleSurfaceProfileSnapshot Neutral { get; } = new(
            null, 1f, 1f, 0f, 1f, 1f);

        public string ProfileId { get; }
        public float ForwardGripMultiplier { get; }
        public float LateralGripMultiplier { get; }
        public float RollingResistanceTorque { get; }
        public float MaxSpeedMultiplier { get; }
        public float DownforceMultiplier { get; }

        public bool IsNeutral => string.IsNullOrEmpty(ProfileId);
    }
}
