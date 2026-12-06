namespace LaFinca.Vehicles
{
    // Domain contract for vehicle movement. Third-party physics adapters implement this.
    public interface IVehicleMotor
    {
        bool IsGrounded { get; }
        float CurrentSpeed { get; }
        void ApplyInput(VehicleMotorInput input);
        void Stop();
    }

    /// <summary>Optional physical reset at an explicit pose discontinuity, not ordinary braking.</summary>
    public interface IVehicleTeleportReset
    {
        void ResetAfterTeleport();
    }
}
