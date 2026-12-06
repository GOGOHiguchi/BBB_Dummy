using System;
using System.Collections.Generic;

namespace LaFinca.Vehicles
{
    // Every Rigidbody/Collider property WheelColliderVehicleMotor.ApplyChassisSetup writes. Values are explicit and
    // only ever appended.
    public enum VehicleRigidbodyProperty
    {
        Mass = 0,
        Drag = 1,
        AngularDrag = 2,
        Interpolation = 3,
        CollisionDetectionMode = 4,
        Constraints = 5,
        CenterOfMass = 6,
        ChassisPhysicMaterial = 7,
    }

    // Who decides a property's runtime value. MotorOwns - the wheel model needs this exact value; the motor always
    // writes it. ProductDefault - the motor writes a product default unless the user marks the property as
    // user-authored. UserAuthored - the user opted out; the motor never writes it and the Rigidbody/Collider value is
    // used. Derived - the Rigidbody value mirrors another authored field; edit that field, not the Rigidbody.
    public enum VehicleRigidbodyAuthority
    {
        MotorOwns = 0,
        ProductDefault = 1,
        UserAuthored = 2,
        Derived = 3,
    }

    // The PRODUCT DEFAULT properties a user may keep from the Rigidbody/Collider instead. Bits are explicit and only
    // ever appended.
    [Flags]
    public enum VehicleRigidbodyUserAuthored
    {
        None = 0,
        Drag = 1 << 0,
        Interpolation = 1 << 1,
        CollisionDetectionMode = 1 << 2,
        ChassisPhysicMaterial = 1 << 3,
    }

    /// <summary>
    /// One row of the Rigidbody authority table, for the Inspector (read-only with the origin) and for tests.
    /// <see cref="AuthoredValue"/> is the value on the component before the motor's setup ran (or now, in Edit Mode);
    /// <see cref="ReplacesAuthoredValue"/> is true when the motor writes a different one.
    /// </summary>
    public readonly struct VehicleRigidbodyAuthorityEntry
    {
        public VehicleRigidbodyAuthorityEntry(VehicleRigidbodyProperty property, VehicleRigidbodyAuthority authority,
            string source, string authoredValue, string appliedValue, bool replacesAuthoredValue)
        {
            Property = property;
            Authority = authority;
            Source = source ?? string.Empty;
            AuthoredValue = authoredValue ?? string.Empty;
            AppliedValue = appliedValue ?? string.Empty;
            ReplacesAuthoredValue = replacesAuthoredValue;
        }

        public VehicleRigidbodyProperty Property { get; }
        public VehicleRigidbodyAuthority Authority { get; }
        public string Source { get; }
        public string AuthoredValue { get; }
        public string AppliedValue { get; }
        public bool ReplacesAuthoredValue { get; }
        public bool MotorWrites => Authority != VehicleRigidbodyAuthority.UserAuthored;

        public override string ToString() =>
            $"{Property}: {Authority} ({Source}) authored={AuthoredValue} applied={AppliedValue}"
            + (ReplacesAuthoredValue ? " [replaced]" : string.Empty);
    }

    /// <summary>
    /// The classification of each property ApplyChassisSetup writes. Pure, so the table is pinned by an EditMode test
    /// per property.
    /// </summary>
    internal static class VehicleRigidbodyAuthorityModel
    {
        public static IReadOnlyList<VehicleRigidbodyProperty> AllProperties { get; } = new[]
        {
            VehicleRigidbodyProperty.Mass,
            VehicleRigidbodyProperty.Drag,
            VehicleRigidbodyProperty.AngularDrag,
            VehicleRigidbodyProperty.Interpolation,
            VehicleRigidbodyProperty.CollisionDetectionMode,
            VehicleRigidbodyProperty.Constraints,
            VehicleRigidbodyProperty.CenterOfMass,
            VehicleRigidbodyProperty.ChassisPhysicMaterial,
        };

        /// <summary>The authority with nobody opting out, i.e. what each property is by design.</summary>
        public static VehicleRigidbodyAuthority DefaultAuthority(VehicleRigidbodyProperty property)
        {
            switch (property)
            {
                case VehicleRigidbodyProperty.Mass:
                    return VehicleRigidbodyAuthority.Derived;
                case VehicleRigidbodyProperty.Drag:
                    return VehicleRigidbodyAuthority.ProductDefault;
                case VehicleRigidbodyProperty.AngularDrag:
                    return VehicleRigidbodyAuthority.Derived;
                case VehicleRigidbodyProperty.Interpolation:
                    return VehicleRigidbodyAuthority.ProductDefault;
                case VehicleRigidbodyProperty.CollisionDetectionMode:
                    return VehicleRigidbodyAuthority.ProductDefault;
                case VehicleRigidbodyProperty.Constraints:
                    return VehicleRigidbodyAuthority.MotorOwns;
                case VehicleRigidbodyProperty.CenterOfMass:
                    return VehicleRigidbodyAuthority.Derived;
                case VehicleRigidbodyProperty.ChassisPhysicMaterial:
                    return VehicleRigidbodyAuthority.ProductDefault;
                default:
                    throw new ArgumentOutOfRangeException(nameof(property), property, "unclassified Rigidbody property");
            }
        }

        /// <summary>The opt-out bit of a PRODUCT DEFAULT property; None for the others, which cannot be opted out.</summary>
        public static VehicleRigidbodyUserAuthored UserAuthoredFlag(VehicleRigidbodyProperty property)
        {
            switch (property)
            {
                case VehicleRigidbodyProperty.Drag:
                    return VehicleRigidbodyUserAuthored.Drag;
                case VehicleRigidbodyProperty.Interpolation:
                    return VehicleRigidbodyUserAuthored.Interpolation;
                case VehicleRigidbodyProperty.CollisionDetectionMode:
                    return VehicleRigidbodyUserAuthored.CollisionDetectionMode;
                case VehicleRigidbodyProperty.ChassisPhysicMaterial:
                    return VehicleRigidbodyUserAuthored.ChassisPhysicMaterial;
                case VehicleRigidbodyProperty.Mass:
                case VehicleRigidbodyProperty.AngularDrag:
                case VehicleRigidbodyProperty.Constraints:
                case VehicleRigidbodyProperty.CenterOfMass:
                    return VehicleRigidbodyUserAuthored.None;
                default:
                    return VehicleRigidbodyUserAuthored.None;
            }
        }

        /// <summary>The effective authority, once the user's opt-outs are applied.</summary>
        public static VehicleRigidbodyAuthority Classify(VehicleRigidbodyProperty property,
            VehicleRigidbodyUserAuthored userAuthored)
        {
            var authority = DefaultAuthority(property);
            if (authority != VehicleRigidbodyAuthority.ProductDefault) return authority;
            var flag = UserAuthoredFlag(property);
            return flag != VehicleRigidbodyUserAuthored.None && (userAuthored & flag) == flag
                ? VehicleRigidbodyAuthority.UserAuthored
                : VehicleRigidbodyAuthority.ProductDefault;
        }

        public static bool MotorWrites(VehicleRigidbodyProperty property, VehicleRigidbodyUserAuthored userAuthored) =>
            Classify(property, userAuthored) != VehicleRigidbodyAuthority.UserAuthored;

        /// <summary>Where the applied value comes from, in the words the Inspector shows ("set by...").</summary>
        public static string DescribeSource(VehicleRigidbodyProperty property, VehicleRigidbodyAuthority authority)
        {
            if (authority == VehicleRigidbodyAuthority.UserAuthored)
            {
                return property == VehicleRigidbodyProperty.ChassisPhysicMaterial
                    ? "the chassis Collider material"
                    : "the Rigidbody";
            }

            switch (property)
            {
                case VehicleRigidbodyProperty.Mass:
                    return "VehicleDefinition.Mass";
                case VehicleRigidbodyProperty.Drag:
                    return "product default (0: the wheels model rolling and braking resistance)";
                case VehicleRigidbodyProperty.AngularDrag:
                    return "WheelColliderVehicleMotor.angularDrag";
                case VehicleRigidbodyProperty.Interpolation:
                    return "product default (Interpolate)";
                case VehicleRigidbodyProperty.CollisionDetectionMode:
                    return "product default (ContinuousDynamic)";
                case VehicleRigidbodyProperty.Constraints:
                    return "the motor (None: suspension and anti-roll need every degree of freedom)";
                case VehicleRigidbodyProperty.CenterOfMass:
                    return "WheelColliderVehicleMotor.centerOfMass";
                case VehicleRigidbodyProperty.ChassisPhysicMaterial:
                    return "product default (low-friction material from WheelColliderVehicleMotor.chassisSurfaceFriction)";
                default:
                    return string.Empty;
            }
        }
    }
}
