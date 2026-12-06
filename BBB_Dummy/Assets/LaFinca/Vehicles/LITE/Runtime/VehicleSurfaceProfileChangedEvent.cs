namespace LaFinca.Vehicles
{
    // Neutral surface-change contract. Carries only the profile Id string and scalar values — never the
    // SurfaceProfileDefinition asset, a collider, or any UnityEngine.Object reference.
    public readonly struct VehicleSurfaceProfileChangedEvent
    {
        public VehicleSurfaceProfileChangedEvent(MidgardDriveVehicle vehicle, VehicleSurfaceProfileSnapshot snapshot)
        {
            Vehicle = vehicle;
            ProfileId = snapshot.ProfileId;
            ForwardGripMultiplier = snapshot.ForwardGripMultiplier;
            LateralGripMultiplier = snapshot.LateralGripMultiplier;
            RollingResistanceTorque = snapshot.RollingResistanceTorque;
            MaxSpeedMultiplier = snapshot.MaxSpeedMultiplier;
            DownforceMultiplier = snapshot.DownforceMultiplier;
        }

        public MidgardDriveVehicle Vehicle { get; }

        // Null/empty means the default asphalt profile (no authored surface).
        public string ProfileId { get; }
        public float ForwardGripMultiplier { get; }
        public float LateralGripMultiplier { get; }
        public float RollingResistanceTorque { get; }
        public float MaxSpeedMultiplier { get; }
        public float DownforceMultiplier { get; }

        public bool IsDefault => string.IsNullOrEmpty(ProfileId);
    }
}
