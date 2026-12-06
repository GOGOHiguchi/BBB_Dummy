namespace LaFinca.Vehicles
{
    /// <summary>
    /// A handbrake drift model a <see cref="VehicleDefinition"/> can name in its Drift Profile slot. The Wheel Collider
    /// Vehicle Motor asks it, every physics step the handbrake matters, how far the rear axle drifts and with which
    /// tyre curve; with no model it uses its own handbrake fields (rear grip floor, recovery time, rear brake share).
    /// </summary>
    /// <remarks>
    /// The definition keeps its serialized <c>driftProfile</c> reference typed as this base, so authored references
    /// survive the move without any data migration (Unity matches the reference by asset, not by field type). The LITE
    /// package ships no subclass: without PRO the slot stays empty and is hidden in the Inspector, and the motor's own
    /// handbrake applies. A model must be stateless: one asset is shared by every vehicle that names it, and the motor
    /// keeps the per-vehicle drift amount.
    /// </remarks>
    public abstract class VehicleDriftProfileAsset : DefinitionAsset
    {
        /// <summary>Share of the vehicle's Braking applied to the rear axle while the handbrake is held.</summary>
        public abstract float RearBrakeScale { get; }

        /// <summary>Lateral grip multiplier of the front axle while drifting; exactly 1 leaves the front untouched.</summary>
        public abstract float FrontGripMultiplier { get; }

        /// <summary>The rear tyre curve at full drift, handed to the wheel's grip composer.</summary>
        public abstract VehicleDriftBlend Blend { get; }

        /// <summary>
        /// One physics step of the 0..1 rear drift amount (0 = gripping, 1 = fully drifting).
        /// </summary>
        /// <param name="currentDriftAmount">The amount after the previous step.</param>
        /// <param name="handbrake">The handbrake channel of this step's input (0..1).</param>
        /// <param name="forwardSpeed">Signed speed along the chassis forward axis, in m/s.</param>
        /// <param name="yawRateDegreesPerSecond">Absolute yaw rate of the body around its up axis.</param>
        /// <param name="deltaTime">The physics step, in seconds.</param>
        public abstract float ResolveNextDriftAmount(float currentDriftAmount, float handbrake, float forwardSpeed,
            float yawRateDegreesPerSecond, float deltaTime);
    }
}
