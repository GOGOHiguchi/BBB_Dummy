using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// The vehicle's power and torque as the hub's Overview shows them. Derived from the drive model and the tuning, not
    /// measured on a road: the drive force at the wheels times the speed, up to the top speed.
    /// </summary>
    public readonly struct VehiclePerformance
    {
        public VehiclePerformance(float powerWatts, float wheelTorque, float engineTorque, float engineTorqueRpm, string basis)
        {
            PowerWatts = powerWatts;
            WheelTorque = wheelTorque;
            EngineTorque = engineTorque;
            EngineTorqueRpm = engineTorqueRpm;
            Basis = basis;
        }

        /// <summary>Peak drive power at the wheels, in watts.</summary>
        public float PowerWatts { get; }

        /// <summary>Peak drive torque at the driven wheels together, in N·m.</summary>
        public float WheelTorque { get; }

        /// <summary>Engine torque at its peak, in N·m, when the vehicle has an engine model (0 without one).</summary>
        public float EngineTorque { get; }

        /// <summary>Engine speed of <see cref="EngineTorque"/>, in rpm.</summary>
        public float EngineTorqueRpm { get; }

        /// <summary>One line on how the numbers are derived.</summary>
        public string Basis { get; }

        public float Horsepower => PowerWatts / 745.7f;
        public float Kilowatts => PowerWatts / 1000f;
    }

    /// <summary>The LITE rating: the drive rule's force (Acceleration × Torque Factor at the driven wheels) up to the top speed.</summary>
    public static class VehiclePerformanceRating
    {
        /// <summary>The rating of the first installed module that rates this vehicle (an engine model), else the LITE one.</summary>
        public static bool TryRate(MidgardDriveVehicle vehicle, out VehiclePerformance performance)
        {
            foreach (var descriptor in VehicleModuleCatalog.Installed.Values)
            {
                try
                {
                    if (descriptor.TryRatePerformance(vehicle, out performance)) return true;
                }
                catch (System.Exception)
                {
                    // a module's rating never breaks the hub
                }
            }

            return TryRateLite(vehicle, out performance);
        }

        public static bool TryRateLite(MidgardDriveVehicle vehicle, out VehiclePerformance performance)
        {
            performance = default;
            var motor = vehicle != null ? vehicle.GetComponent<WheelColliderVehicleMotor>() : null;
            var definition = vehicle != null ? vehicle.Definition : null;
            if (motor == null || definition == null) return false;
            float torque = PeakWheelTorque(definition, motor);
            float radius = DrivenWheelRadius(motor);
            performance = new VehiclePerformance(torque / radius * definition.MaxSpeed, torque, 0f, 0f,
                "From the drive rule: Acceleration × Torque Factor at the driven wheels, held up to Top Speed.");
            return true;
        }

        /// <summary>The LITE peak drive torque at the driven wheels together, in N·m.</summary>
        public static float PeakWheelTorque(VehicleDefinition definition, WheelColliderVehicleMotor motor) =>
            definition.Acceleration * new SerializedObject(motor).FindProperty("motorTorqueFactor").floatValue;

        /// <summary>Mean radius of the driven wheels, in metres (0.35 when none drives).</summary>
        public static float DrivenWheelRadius(WheelColliderVehicleMotor motor)
        {
            var radii = motor.GetComponentsInChildren<VehicleWheelBinding>(true)
                .Where(wheel => wheel != null && wheel.CanDrive)
                .Select(wheel => new SerializedObject(wheel).FindProperty("radius").floatValue)
                .Where(radius => radius > 0.01f)
                .ToList();
            return radii.Count > 0 ? radii.Average() : 0.35f;
        }
    }
}
