namespace LaFinca.Vehicles
{
    // Which authoring path decides a wheel's spring and damper. Values are explicit and only ever appended.
    public enum VehicleWheelSuspensionSource
    {
        // The axle profile is off: the wheel's own spring, damper and travel are used as authored.
        WheelValues = 0,
        // The axle profile is on: spring and damper are derived from the axle's frequency and damping ratio.
        AxleProfile = 1,
        // The axle profile is on and this wheel overrides it with its own frequency and damping ratio.
        WheelOverride = 2,
    }

    /// <summary>
    /// The suspension a wheel ends up with and where it comes from, for the Inspector. Read-only; built from the same
    /// resolver the motor uses at runtime.
    /// </summary>
    public readonly struct VehicleWheelSuspensionReport
    {
        public VehicleWheelSuspensionReport(VehicleWheelSuspensionSource source, VehicleAxle axle, float sprungMass,
            float frequencyHz, float dampingRatio, float spring, float damper, float travelDistance, float targetPosition)
        {
            Source = source;
            Axle = axle;
            SprungMass = sprungMass;
            FrequencyHz = frequencyHz;
            DampingRatio = dampingRatio;
            Spring = spring;
            Damper = damper;
            TravelDistance = travelDistance;
            TargetPosition = targetPosition;
        }

        public VehicleWheelSuspensionSource Source { get; }
        public VehicleAxle Axle { get; }

        /// <summary>Mass this wheel carries, in kg (0 when the source is <see cref="VehicleWheelSuspensionSource.WheelValues"/>).</summary>
        public float SprungMass { get; }

        /// <summary>Ride frequency in Hz (0 when the source is <see cref="VehicleWheelSuspensionSource.WheelValues"/>).</summary>
        public float FrequencyHz { get; }

        /// <summary>Damping ratio, 1 = critical (0 when the source is <see cref="VehicleWheelSuspensionSource.WheelValues"/>).</summary>
        public float DampingRatio { get; }

        /// <summary>Spring rate in N/m.</summary>
        public float Spring { get; }

        /// <summary>Damper rate in N·s/m.</summary>
        public float Damper { get; }

        /// <summary>Suspension travel in m.</summary>
        public float TravelDistance { get; }

        /// <summary>Rest position along the travel, 0 = fully extended, 1 = fully compressed.</summary>
        public float TargetPosition { get; }
    }
}
