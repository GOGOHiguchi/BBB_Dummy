namespace LaFinca.Vehicles
{
    // The drive extension points of the Wheel Collider Vehicle Motor, beside the surface and suspension ones. The
    // PRO tier plugs its engine and gearbox, differential, driving assists, boost and cruise control in through them;
    // any add-on may implement them too. Each is a small interface that never grows. Discovery is the same as the other
    // extensions: the components on the motor's GameObject, found when the motor wakes up and again on
    // RefreshExtensions. Without them the motor runs the LITE rule exactly: total drive torque from the throttle and
    // the definition, split evenly over the driven wheels, no per-wheel adjustment, the driver's command as sent.

    /// <summary>
    /// What the motor resolved for this physics step before the drivetrain is asked: the command, the speeds and the LITE
    /// rule's own total drive torque (signed, negative in reverse; already gated by the top and reverse speeds).
    /// </summary>
    public readonly struct VehicleDriveRequest
    {
        public VehicleDriveRequest(VehicleMotorInput input, float forwardSpeed, float maxSpeed, float reverseMaxSpeed,
            float liteDriveTorque, float peakDriveTorque, float deltaTime)
        {
            Input = input;
            ForwardSpeed = forwardSpeed;
            MaxSpeed = maxSpeed;
            ReverseMaxSpeed = reverseMaxSpeed;
            LiteDriveTorque = liteDriveTorque;
            PeakDriveTorque = peakDriveTorque;
            DeltaTime = deltaTime;
        }

        /// <summary>The command applied this step (after any input modifier).</summary>
        public VehicleMotorInput Input { get; }

        /// <summary>Speed along the vehicle's forward axis, in m/s (negative when rolling back).</summary>
        public float ForwardSpeed { get; }

        /// <summary>Top speed this step, in m/s (definition x surface x speed-limit modifiers).</summary>
        public float MaxSpeed { get; }

        /// <summary>Reverse top speed this step, in m/s.</summary>
        public float ReverseMaxSpeed { get; }

        /// <summary>Total drive torque the LITE rule would send to the driven wheels, in N·m (signed).</summary>
        public float LiteDriveTorque { get; }

        /// <summary>The LITE rule's full-throttle total drive torque, in N·m (definition Acceleration x Motor Torque Factor).</summary>
        public float PeakDriveTorque { get; }

        /// <summary>The physics step, in seconds.</summary>
        public float DeltaTime { get; }
    }

    /// <summary>The drivetrain's answer for one physics step.</summary>
    public readonly struct VehicleDriveResult
    {
        public VehicleDriveResult(float driveTorque, float engineBrakeTorque)
        {
            DriveTorque = driveTorque;
            EngineBrakeTorque = engineBrakeTorque;
        }

        /// <summary>Total drive torque for the driven wheels, in N·m (signed, negative in reverse).</summary>
        public float DriveTorque { get; }

        /// <summary>Total engine-brake torque for the driven wheels, in N·m (0 or more), added to their brakes.</summary>
        public float EngineBrakeTorque { get; }
    }

    /// <summary>
    /// Replaces the LITE drive rule (torque straight from the throttle) with an engine, a gearbox and a differential. One per
    /// vehicle, on the motor's GameObject. Asked once per physics step, after the motor gated the LITE torque by speed.
    /// </summary>
    public interface IVehicleDrivetrain
    {
        /// <summary>Total drive and engine-brake torque for this step.</summary>
        VehicleDriveResult ResolveDrive(in VehicleDriveRequest request);

        /// <summary>
        /// Share of the drive torque that goes to one wheel, by the motor's wheel index. The shares of the driven wheels
        /// add up to 1 (an even split is 1 / number of driven wheels); a wheel that does not drive ignores its share.
        /// </summary>
        float GetDriveShare(int wheelIndex);
    }

    /// <summary>What a per-wheel torque modifier knows about one wheel in one physics step.</summary>
    public readonly struct VehicleWheelTorqueContext
    {
        public VehicleWheelTorqueContext(int wheelIndex, VehicleWheelBinding wheel, VehicleAxle axle, float forwardSpeed,
            VehicleMotorInput input, float deltaTime)
        {
            WheelIndex = wheelIndex;
            Wheel = wheel;
            Axle = axle;
            ForwardSpeed = forwardSpeed;
            Input = input;
            DeltaTime = deltaTime;
        }

        public int WheelIndex { get; }
        public VehicleWheelBinding Wheel { get; }
        public VehicleAxle Axle { get; }

        /// <summary>Speed along the vehicle's forward axis, in m/s.</summary>
        public float ForwardSpeed { get; }

        /// <summary>The command applied this step.</summary>
        public VehicleMotorInput Input { get; }

        public float DeltaTime { get; }
    }

    /// <summary>
    /// Adjusts one wheel's drive and service-brake torque right before the motor writes them to its Wheel Collider (ABS,
    /// traction control, stability control, boost). Any number per vehicle, on the motor's GameObject, called in
    /// <see cref="Order"/> (lower first) for every wheel every physics step.
    /// </summary>
    public interface IVehicleWheelTorqueModifier
    {
        /// <summary>Call order among the vehicle's modifiers (lower first; ties keep component order).</summary>
        int Order { get; }

        /// <summary>Changes the wheel's drive torque (N·m, signed) and brake torque (N·m, 0 or more) for this step.</summary>
        void ModifyWheelTorque(in VehicleWheelTorqueContext context, ref float driveTorque, ref float brakeTorque);
    }

    /// <summary>
    /// Rewrites the command the motor applies in a physics step (cruise control, speed limiter, launch control, drift
    /// assist). Any number per vehicle, on the motor's GameObject, chained in <see cref="Order"/> (lower first). The
    /// driver's own command is kept apart: the next step starts again from it, never from a modified one.
    /// </summary>
    public interface IVehicleInputModifier
    {
        /// <summary>Call order among the vehicle's modifiers (lower first; ties keep component order).</summary>
        int Order { get; }

        /// <summary>The command to apply this step, from the previous modifier's (or the driver's) command.</summary>
        VehicleMotorInput ModifyInput(VehicleMotorInput input, WheelColliderVehicleMotor motor, float deltaTime);
    }

    /// <summary>Raises or lowers the top speed for a while (boost). Any number per vehicle; the multipliers multiply.</summary>
    public interface IVehicleSpeedLimitModifier
    {
        /// <summary>Multiplier of the top speed this step (1 = unchanged).</summary>
        float MaxSpeedMultiplier { get; }
    }
}
