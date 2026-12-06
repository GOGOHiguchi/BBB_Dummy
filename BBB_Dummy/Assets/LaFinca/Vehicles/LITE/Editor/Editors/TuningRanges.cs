using System;
using System.Collections.Generic;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// Slider range, recommended band and unit of the fields people tune most. The recommended band comes from the
    /// product presets and the demo vehicles (Sedan, Arcade, Heavy; hatch, buggy, pickup). It only guides: any value
    /// can be typed, and nothing is clamped.
    /// </summary>
    internal sealed class TuningRange
    {
        public TuningRange(float min, float max, float low, float high, string unit, string reference = null,
            Func<float, string> convert = null, string format = "0.##")
        {
            Min = min;
            Max = max;
            Low = low;
            High = high;
            Unit = unit;
            Reference = reference;
            Convert = convert;
            Format = format;
        }

        public float Min { get; }
        public float Max { get; }
        public float Low { get; }
        public float High { get; }
        public string Unit { get; }
        public string Reference { get; }
        public Func<float, string> Convert { get; }
        public string Format { get; }
    }

    internal static class TuningRanges
    {
        private static string Kmh(float metresPerSecond) => "≈ " + (metresPerSecond * 3.6f).ToString("0") + " km/h";

        private static readonly Dictionary<string, TuningRange> Ranges = new Dictionary<string, TuningRange>
        {
            // Vehicle Definition
            ["VehicleDefinition.mass"] = new TuningRange(300f, 6000f, 900f, 3500f, "kg", "Sedan 1350 · Arcade 1150 · Heavy 3200", format: "0"),
            ["VehicleDefinition.maxSpeed"] = new TuningRange(5f, 100f, 20f, 55f, "m/s", "Sedan 33 · Arcade 38 · Heavy 25", Kmh),
            ["VehicleDefinition.acceleration"] = new TuningRange(5f, 80f, 20f, 45f, string.Empty, "Sedan 28 · Arcade 40 · Heavy 30"),
            ["VehicleDefinition.braking"] = new TuningRange(10f, 100f, 35f, 55f, string.Empty, "Sedan 42 · Arcade 50 · Heavy 40"),
            ["VehicleDefinition.turnSpeed"] = new TuningRange(30f, 300f, 70f, 170f, "°/s", "Sedan 110 · Arcade 160 · Heavy 80", format: "0"),

            // Wheel Collider Vehicle Motor
            ["WheelColliderVehicleMotor.maxSteerAngleAtLowSpeed"] = new TuningRange(5f, 50f, 25f, 38f, "°", "most cars 28–35"),
            ["WheelColliderVehicleMotor.maxSteerAngleAtHighSpeed"] = new TuningRange(1f, 30f, 3f, 14f, "°", "keep it below the low-speed angle"),
            ["WheelColliderVehicleMotor.frontAxleSuspension.frequencyHz"] = new TuningRange(0.5f, 4f, 1f, 2f, "Hz", "soft 1.0 · sporty 1.8"),
            ["WheelColliderVehicleMotor.rearAxleSuspension.frequencyHz"] = new TuningRange(0.5f, 4f, 1f, 2f, "Hz", "soft 1.0 · sporty 1.8"),
            ["WheelColliderVehicleMotor.frontAxleSuspension.dampingRatio"] = new TuningRange(0f, 1.5f, 0.3f, 0.6f, string.Empty, "1 = no bounce"),
            ["WheelColliderVehicleMotor.rearAxleSuspension.dampingRatio"] = new TuningRange(0f, 1.5f, 0.3f, 0.6f, string.Empty, "1 = no bounce"),
            ["WheelColliderVehicleMotor.antiRollStiffness"] = new TuningRange(0f, 30000f, 3000f, 16000f, "N/m", "0 = off · raise it if the car tips", format: "0"),
            ["WheelColliderVehicleMotor.angularDrag"] = new TuningRange(0f, 5f, 0.3f, 1.5f, string.Empty),

            // Wheel Collider Vehicle Motor, Advanced tab (the reference is the motor's default)
            ["WheelColliderVehicleMotor.reverseSpeedFactor"] = new TuningRange(0.1f, 1f, 0.3f, 0.6f, "×", "default 0.45 of top speed"),
            ["WheelColliderVehicleMotor.motorTorqueFactor"] = new TuningRange(10f, 400f, 80f, 200f, "N·m", "default 120", format: "0"),
            ["WheelColliderVehicleMotor.brakeTorqueFactor"] = new TuningRange(5f, 150f, 30f, 70f, "N·m", "default 44", format: "0"),
            ["WheelColliderVehicleMotor.idleBrakeTorque"] = new TuningRange(0f, 50f, 2f, 15f, "N·m", "default 8 · 0 = the car coasts", format: "0.#"),
            ["WheelColliderVehicleMotor.extraDownforce"] = new TuningRange(0f, 15f, 1f, 4f, "m/s²", "default 2"),
            ["WheelColliderVehicleMotor.traversableDownforceMultiplier"] = new TuningRange(0f, 1f, 0.4f, 0.8f, "×", "default 0.65"),
            ["WheelColliderVehicleMotor.launchableDownforceMultiplier"] = new TuningRange(0f, 1f, 0f, 0.2f, "×", "default 0.05 · low = the car flies off ramps"),
            ["WheelColliderVehicleMotor.softBlockerDownforceMultiplier"] = new TuningRange(0f, 3f, 1f, 1.5f, "×", "default 1.2"),
            ["WheelColliderVehicleMotor.launchAssistMinSpeed"] = new TuningRange(0f, 30f, 5f, 12f, "m/s", "default 8", Kmh),
            ["WheelColliderVehicleMotor.launchAssistVelocityBoost"] = new TuningRange(0f, 10f, 1.5f, 3.5f, "m/s", "default 2.35"),
            ["WheelColliderVehicleMotor.traversableClimbAssistSpeed"] = new TuningRange(0f, 15f, 3f, 6f, "m/s", "default 4.5"),
            ["WheelColliderVehicleMotor.traversableClimbTorqueMultiplier"] = new TuningRange(1f, 4f, 1.2f, 1.6f, "×", "default 1.35"),
            ["WheelColliderVehicleMotor.launchableClimbAssistSpeed"] = new TuningRange(0f, 15f, 4f, 8f, "m/s", "default 6"),
            ["WheelColliderVehicleMotor.launchableClimbTorqueMultiplier"] = new TuningRange(1f, 4f, 1.5f, 2.2f, "×", "default 1.85"),
            ["WheelColliderVehicleMotor.steerAngleResponse"] = new TuningRange(20f, 600f, 90f, 250f, "°/s", "default 150 · low = lazy steering", format: "0"),
            ["WheelColliderVehicleMotor.chassisSurfaceFriction"] = new TuningRange(0f, 1f, 0.05f, 0.3f, string.Empty, "default 0.12 · low = slides along walls"),
            ["WheelColliderVehicleMotor.frontAxleMassShare"] = new TuningRange(0f, 1f, 0.4f, 0.62f, string.Empty, "0.5 = even · front-engine cars 0.55–0.6"),
            ["WheelColliderVehicleMotor.recoverMaxSpeed"] = new TuningRange(0f, 10f, 1f, 4f, "m/s", "default 2.5"),
            ["WheelColliderVehicleMotor.recoverUprightDotThreshold"] = new TuningRange(-1f, 1f, 0.3f, 0.6f, string.Empty, "default 0.45 · 1 = upright"),
            ["WheelColliderVehicleMotor.recoverLiftHeight"] = new TuningRange(0f, 4f, 0.8f, 1.6f, "m", "default 1.15"),
            ["WheelColliderVehicleMotor.recoverTransitionDuration"] = new TuningRange(0.05f, 3f, 0.3f, 0.9f, "s", "default 0.55"),
            ["WheelColliderVehicleMotor.driftGripFloor"] = new TuningRange(0f, 1f, 0.1f, 0.4f, string.Empty, "Sedan 0.15 · 1 = no drift"),
            ["WheelColliderVehicleMotor.driftGripRecoveryTau"] = new TuningRange(0.01f, 1f, 0.05f, 0.3f, "s", "default 0.1 · small = snappy"),
            ["WheelColliderVehicleMotor.handbrakeBrakeScale"] = new TuningRange(0f, 1.5f, 0.3f, 1f, "×", "Sedan 0.8 · Heavy 1.0"),
            ["WheelColliderVehicleMotor.handbrakeFrontBrakeShare"] = new TuningRange(0f, 1f, 0f, 0.4f, string.Empty, "Sedan 0.35 · Arcade 0.25"),
            ["WheelColliderVehicleMotor.antiRollFrontShare"] = new TuningRange(0f, 1f, 0.4f, 0.65f, string.Empty, "default 0.5 · more front = less oversteer"),
            ["WheelColliderVehicleMotor.frontAxleSuspension.travelDistance"] = new TuningRange(0.05f, 0.6f, 0.15f, 0.35f, "m"),
            ["WheelColliderVehicleMotor.rearAxleSuspension.travelDistance"] = new TuningRange(0.05f, 0.6f, 0.15f, 0.35f, "m"),
            ["WheelColliderVehicleMotor.frontAxleSuspension.targetPosition"] = new TuningRange(0f, 1f, 0.3f, 0.6f, string.Empty, "0.5 = mid-travel"),
            ["WheelColliderVehicleMotor.rearAxleSuspension.targetPosition"] = new TuningRange(0f, 1f, 0.3f, 0.6f, string.Empty, "0.5 = mid-travel"),

            // Vehicle Wheel Binding
            ["VehicleWheelBinding.radius"] = new TuningRange(0.1f, 1.2f, 0.28f, 0.5f, "m", "car 0.30–0.36"),
            ["VehicleWheelBinding.suspensionSpring"] = new TuningRange(5000f, 150000f, 15000f, 80000f, "N/m", format: "0"),
            ["VehicleWheelBinding.suspensionDamper"] = new TuningRange(500f, 20000f, 1500f, 8000f, "N·s/m", format: "0"),
            ["VehicleWheelBinding.suspensionDistance"] = new TuningRange(0.05f, 0.6f, 0.15f, 0.35f, "m"),
        };

        /// <summary>Every entry, "TypeName.path" to range (for the tests).</summary>
        internal static IReadOnlyDictionary<string, TuningRange> All => Ranges;

        public static bool TryGet(Type ownerType, string path, out TuningRange range)
        {
            for (var type = ownerType; type != null; type = type.BaseType)
            {
                if (Ranges.TryGetValue(type.Name + "." + path, out range)) return true;
            }

            range = null;
            return false;
        }
    }
}
