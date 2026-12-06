using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// What the Midgard Drive Vehicle hub shows in its default view, declared once so the hub draws it and the census tests
    /// count it (at most 30 fields for the player car).
    /// </summary>
    internal static class VehicleHubLayout
    {
        internal enum Owner
        {
            Chassis,
            Definition,
            Motor,
            FrontAxle,
            RearAxle,
        }

        internal readonly struct Slot
        {
            public Slot(string section, Owner owner, string path)
            {
                Section = section;
                Owner = owner;
                Path = path;
            }

            public string Section { get; }
            public Owner Owner { get; }
            public string Path { get; }
        }

        /// <summary>Hub sections, in display order.</summary>
        internal static readonly string[] Sections =
        {
            "Overview", "Validation", "Physics", "Wheels", "Suspension", "Handling", "Modules", "Advanced", "Debug",
        };

        /// <summary>
        /// The hub's tabs, in display order. They replace the foldout sections above (kept as the record);
        /// Validation became the Setup checks card of Overview.
        /// </summary>
        internal static readonly string[] Tabs = { "Overview", "Physics", "Wheels", "Suspension", "Handling", "Modules", "Advanced", "Debug" };

        /// <summary>Tabs only add-on cards fill, in this order, between Handling and Modules.</summary>
        internal static readonly string[] AddOnTabs = { "Surfaces", "Input", "Feel" };

        internal static readonly string[] AxleRolePaths = { "canDrive", "canSteer", "canBrake", "radius" };
        internal static readonly string[] AxleProfilePaths =
        {
            "frontAxleSuspension.frequencyHz", "frontAxleSuspension.dampingRatio",
            "rearAxleSuspension.frequencyHz", "rearAxleSuspension.dampingRatio",
        };
        internal static readonly string[] WheelSuspensionPaths = { "suspensionSpring", "suspensionDamper" };

        /// <summary>The default-view slots. With the axle profile off, each axle shows its wheels' spring and damper instead.</summary>
        internal static IEnumerable<Slot> DefaultSlots(bool axleProfileOn)
        {
            yield return new Slot("Overview", Owner.Chassis, "definition");

            yield return new Slot("Physics/Mass", Owner.Definition, "mass");
            yield return new Slot("Physics/Mass", Owner.Motor, "centerOfMass");
            yield return new Slot("Physics/Drive", Owner.Definition, "maxSpeed");
            yield return new Slot("Physics/Drive", Owner.Definition, "acceleration");
            yield return new Slot("Physics/Steering", Owner.Definition, "turnSpeed");
            yield return new Slot("Physics/Steering", Owner.Motor, "maxSteerAngleAtLowSpeed");
            yield return new Slot("Physics/Steering", Owner.Motor, "maxSteerAngleAtHighSpeed");
            yield return new Slot("Physics/Brakes", Owner.Definition, "braking");

            foreach (var path in AxleRolePaths) yield return new Slot("Wheels/Front Axle", Owner.FrontAxle, path);
            foreach (var path in AxleRolePaths) yield return new Slot("Wheels/Rear Axle", Owner.RearAxle, path);

            yield return new Slot("Suspension", Owner.Motor, "suspensionProfileEnabled");
            if (axleProfileOn)
            {
                foreach (var path in AxleProfilePaths) yield return new Slot("Suspension", Owner.Motor, path);
            }
            else
            {
                foreach (var path in WheelSuspensionPaths) yield return new Slot("Suspension/Front Axle", Owner.FrontAxle, path);
                foreach (var path in WheelSuspensionPaths) yield return new Slot("Suspension/Rear Axle", Owner.RearAxle, path);
            }

            yield return new Slot("Handling", Owner.Motor, "antiRollStiffness");
            yield return new Slot("Handling", Owner.Definition, "driftProfile");
        }

        internal static Type OwnerType(Owner owner) => owner switch
        {
            Owner.Chassis => typeof(MidgardDriveVehicle),
            Owner.Definition => typeof(VehicleDefinition),
            Owner.Motor => typeof(WheelColliderVehicleMotor),
            Owner.FrontAxle => typeof(VehicleWheelBinding),
            Owner.RearAxle => typeof(VehicleWheelBinding),
            _ => throw new ArgumentOutOfRangeException(nameof(owner), owner, null),
        };

        /// <summary>
        /// The field budget of for a vehicle root: the hub's default slots (each axle counts once, however many wheels
        /// it has) plus the default view of every other product component on the root that has a census. The motor's
        /// own Inspector shows no field by default (it is tuned from the hub). Only components whose assembly name
        /// passes <paramref name="assemblyFilter"/> are counted.
        /// </summary>
        internal static List<string> DefaultViewFields(MidgardDriveVehicle chassis, Func<string, bool> assemblyFilter)
        {
            var fields = new List<string>();
            if (chassis == null) return fields;
            var motor = chassis.GetComponent<WheelColliderVehicleMotor>();
            var profileOn = motor != null && motor.SuspensionProfileEnabled;
            foreach (var slot in DefaultSlots(profileOn))
            {
                if (slot.Owner == Owner.Definition && chassis.Definition == null) continue;
                if (slot.Owner != Owner.Chassis && slot.Owner != Owner.Definition && motor == null) continue;
                fields.Add($"{slot.Section}: {OwnerType(slot.Owner).Name}.{slot.Path}");
            }

            foreach (var component in chassis.GetComponents<MonoBehaviour>())
            {
                if (component == null || component is MidgardDriveVehicle || component is WheelColliderVehicleMotor) continue;
                if (!assemblyFilter(component.GetType().Assembly.GetName().Name)) continue;
                if (!FieldCensus.TryGet(component.GetType(), out var census)) continue;
                var serializedObject = new SerializedObject(component);
                fields.AddRange(TieredInspector.DefaultViewEntries(census, serializedObject)
                    .Select(entry => $"{census.Title}: {component.GetType().Name}.{entry.Path}"));
            }

            return fields;
        }

        internal static bool IsCoreAssembly(string assemblyName) =>
            assemblyName.StartsWith("LaFinca.Vehicles", StringComparison.Ordinal)
            && !assemblyName.StartsWith("LaFinca.Vehicles.CombatKit", StringComparison.Ordinal);

        internal static bool IsCombatKitAssembly(string assemblyName) =>
            assemblyName.StartsWith("LaFinca.Vehicles.CombatKit", StringComparison.Ordinal);
    }
}
