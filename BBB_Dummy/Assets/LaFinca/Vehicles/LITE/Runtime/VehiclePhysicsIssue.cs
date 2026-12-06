namespace LaFinca.Vehicles
{
    // Severity of a physics setup finding. Info explains what the product does with the setup; Warning means the
    // vehicle probably does not behave as authored. Neither one stops the vehicle.
    public enum VehiclePhysicsIssueSeverity
    {
        Info = 0,
        Warning = 1,
    }

    // The physics setup findings the motor reports instead of failing or correcting silently. Values are explicit and
    // only ever appended.
    public enum VehiclePhysicsIssueCode
    {
        None = 0,

        // Axle model.
        AxleAmbiguousWheelPosition = 1,
        AxleWithoutFrontWheels = 2,
        AxleWithoutRearWheels = 3,
        SteeringOnlyOnRearAxle = 4,
        AuthoredAxleDisagreesWithPosition = 5,
        NonSteeringFrontWheel = 6,
        SteeringRearWheel = 7,
        AntiRollAxleUnpaired = 8,

        // Rigidbody authority.
        RigidbodyValueReplaced = 20,

        // Physics environment.
        FixedTimestepDiffersFromReference = 40,
        SuspensionFrequencyAboveTimestepCeiling = 41,
        GravityDiffersFromReference = 42,
        SolverIterationsDifferFromReference = 43,
    }

    /// <summary>One physics setup finding, with the object it is about.</summary>
    public readonly struct VehiclePhysicsIssue
    {
        public VehiclePhysicsIssue(VehiclePhysicsIssueCode code, VehiclePhysicsIssueSeverity severity,
            string message, UnityEngine.Object context = null)
        {
            Code = code;
            Severity = severity;
            Message = message ?? string.Empty;
            Context = context;
        }

        public VehiclePhysicsIssueCode Code { get; }
        public VehiclePhysicsIssueSeverity Severity { get; }
        public string Message { get; }
        public UnityEngine.Object Context { get; }

        public override string ToString() => $"{Severity} {Code}: {Message}";
    }
}
