namespace LaFinca.Vehicles
{
    public readonly struct VehicleGroundingChangedEvent
    {
        public VehicleGroundingChangedEvent(MidgardDriveVehicle vehicle, bool wasGrounded, bool isGrounded)
        {
            Vehicle = vehicle;
            WasGrounded = wasGrounded;
            IsGrounded = isGrounded;
        }

        public MidgardDriveVehicle Vehicle { get; }
        public bool WasGrounded { get; }
        public bool IsGrounded { get; }
    }
}
