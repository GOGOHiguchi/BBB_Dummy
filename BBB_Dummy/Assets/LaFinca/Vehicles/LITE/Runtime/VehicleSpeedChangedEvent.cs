namespace LaFinca.Vehicles
{
    public readonly struct VehicleSpeedChangedEvent
    {
        public VehicleSpeedChangedEvent(MidgardDriveVehicle vehicle, float previousSpeed, float currentSpeed)
        {
            Vehicle = vehicle;
            PreviousSpeed = previousSpeed;
            CurrentSpeed = currentSpeed;
        }

        public MidgardDriveVehicle Vehicle { get; }
        public float PreviousSpeed { get; }
        public float CurrentSpeed { get; }
    }
}
