using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>Stable ids of the Vehicle Core validation rules. Only ever appended.</summary>
    public static class CoreRuleIds
    {
        public const string DefinitionMissing = "VEH001";
        public const string MotorMissing = "VEH002";
        public const string MotorCapabilitiesMissing = "VEH003";
        public const string NoWheels = "VEH004";
        public const string MassAtDefault = "VEH005";
        public const string ForwardAxis = "VEH006";
        public const string AllWheelsSteer = "VEH007";
        public const string RideHeight = "VEH008";
        public const string SuspensionAboveCeiling = "VEH009";
        public const string WheelSuspensionReplaced = "VEH010";
        public const string RigidbodyValueReplaced = "VEH011";
        public const string WheelVisualMissing = "VEH012";
        public const string HighSpeedSteerAboveLowSpeed = "VEH013";
        public const string TyreCurveDegenerate = "VEH014";
        // VEH015 and VEH016 are checked by the PRO tier (ProValidationRules), with the Drift Profile. The ids stay
        // reserved here so they are never reused.
        public const string DriftCurveDegenerate = "VEH015";
        public const string DriftContainmentInverted = "VEH016";
        public const string FrontMassShareMismatch = "VEH017";
        public const string PhysicsEnvironment = "VEH018";
        public const string AxleAmbiguous = "VEH019";
        public const string AxleNote = "VEH020";
        public const string InvalidId = "VEH021";
        public const string ChassisColliderMissing = "VEH022";
        public const string ModuleNotConfigured = "MOD001";
    }

    /// <summary>
    /// The Vehicle Core rules. Each rule detects and explains; a Fix is offered only when the correction is safe and it
    /// reproduces what the product would otherwise do silently (the old OnValidate clamps) or what runs anyway (the
    /// motor's Rigidbody values). Nothing here writes unless a Fix is applied.
    /// </summary>
    internal sealed class CoreValidationRules : VehicleValidationProvider
    {
        /// <summary>Mass the "Set typical mass" Fix writes, in kg.</summary>
        internal const float TypicalCarMass = 1500f;

        /// <summary>Where the "Create Definition" Fix saves new assets. Tests point it at a temporary folder.</summary>
        internal static string DefinitionFolderOverride;

        private static readonly (System.Type type, string name)[] MotorCapabilities =
        {
            (typeof(IVehicleWheelSlipSource), "wheel slip"),
            (typeof(IVehicleSurfaceSource), "surface"),
            (typeof(IVehicleExternalMotionYield), "external motion"),
            (typeof(IVehicleSelfRighting), "self-righting"),
            (typeof(IVehicleHandlingAssist), "handling assist"),
            (typeof(IVehicleStoppingEstimator), "stopping estimate"),
            (typeof(IVehicleTeleportReset), "teleport reset"),
        };

        public override void ValidateVehicle(MidgardDriveVehicle chassis, List<ValidationIssue> issues)
        {
            CheckDefinition(chassis, issues);

            // TryGetComponent: an interface lookup must not see the Editor's fake-null placeholder.
            if (!chassis.TryGetComponent<IVehicleMotor>(out var motor))
            {
                issues.Add(new ValidationIssue(CoreRuleIds.MotorMissing, ValidationSeverity.Error,
                    "No motor on this vehicle, so it cannot move. Add a Wheel Collider Vehicle Motor (or your own IVehicleMotor).",
                    chassis, "Add Wheel Collider Vehicle Motor",
                    () => ValidationFixes.AddComponent<WheelColliderVehicleMotor>(chassis.gameObject)));
                return;
            }

            CheckMotorCapabilities(motor, chassis, issues);

            var wheelMotor = motor as WheelColliderVehicleMotor;
            if (wheelMotor == null) return;

            if (chassis.GetComponent<Collider>() == null)
            {
                issues.Add(new ValidationIssue(CoreRuleIds.ChassisColliderMissing, ValidationSeverity.Warning,
                    "The chassis has no collider: the body has no collision shape and hits nothing. Add a Box Collider sized to the body.",
                    chassis));
            }

            var wheels = chassis.GetComponentsInChildren<VehicleWheelBinding>(true);
            if (wheels.Length == 0)
            {
                issues.Add(new ValidationIssue(CoreRuleIds.NoWheels, ValidationSeverity.Error,
                    "No Vehicle Wheel Binding under this GameObject. Add child objects with a Vehicle Wheel Binding (it adds the WheelCollider) for each wheel.",
                    chassis));
                return;
            }

            CheckPhysicsFindings(wheelMotor, issues);
            CheckAllWheelsSteer(wheelMotor, wheels, issues);
            CheckSuspensionCeiling(wheelMotor, wheels, issues);
            CheckWheelSuspensionReplaced(wheelMotor, wheels, issues);
            CheckFrontMassShare(wheelMotor, wheels, issues);
            CheckRigidbodyAuthority(wheelMotor, issues);
            CheckRideHeight(wheelMotor, chassis, wheels, issues);
        }

        public override void ValidateObject(Object target, List<ValidationIssue> issues)
        {
            switch (target)
            {
                case WheelColliderVehicleMotor motor:
                    CheckSteerAngles(motor, issues);
                    break;
                case VehicleWheelBinding wheel:
                    CheckWheelVisual(wheel, issues);
                    CheckTyreCurve(wheel, issues);
                    break;
                case VehicleDefinition definition:
                    CheckMass(definition, issues);
                    CheckId(definition, issues);
                    break;
                case DefinitionAsset asset:
                    CheckId(asset, issues);
                    break;
            }
        }

        // ---- VEH001 / MOD001 ----

        private static void CheckDefinition(MidgardDriveVehicle chassis, List<ValidationIssue> issues)
        {
            if (chassis.Definition == null)
            {
                issues.Add(new ValidationIssue(CoreRuleIds.DefinitionMissing, ValidationSeverity.Error,
                    "No Vehicle Definition assigned. The chassis disables itself on Play without one.",
                    chassis, "Create Definition", () => CreateDefinitionFor(chassis)));
            }

            foreach (var status in VehicleModuleCatalog.GetStatuses(chassis))
            {
                if (status.State == VehicleModuleState.Enabled) status.Descriptor.ValidateConfiguration(chassis, issues);
            }
        }

        internal static VehicleDefinition CreateDefinitionFor(MidgardDriveVehicle chassis)
        {
            var folder = DefinitionFolderOverride ?? SuggestedFolder(chassis);
            var path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{chassis.gameObject.name.Replace(' ', '_')}Definition.asset");
            var definition = ScriptableObject.CreateInstance<VehicleDefinition>();
            AssetDatabase.CreateAsset(definition, path);

            // A fresh definition gets a usable mass instead of the 1 kg field default (rule VEH005).
            var serializedDefinition = new SerializedObject(definition);
            serializedDefinition.FindProperty("mass").floatValue = TypicalCarMass;
            serializedDefinition.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();

            ValidationFixes.SetObject(chassis, "definition", definition, "Create Vehicle Definition");
            return definition;
        }

        internal static string SuggestedFolder(Component component)
        {
            var prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(component.gameObject);
            if (string.IsNullOrEmpty(prefabPath))
            {
                var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetPrefabStage(component.gameObject);
                prefabPath = stage != null ? stage.assetPath : null;
            }

            if (string.IsNullOrEmpty(prefabPath))
            {
                var scenePath = component.gameObject.scene.path;
                prefabPath = string.IsNullOrEmpty(scenePath) ? null : scenePath;
            }

            var folder = string.IsNullOrEmpty(prefabPath) ? "Assets" : Path.GetDirectoryName(prefabPath)?.Replace('\\', '/');
            return string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets") ? "Assets" : folder;
        }

        // ---- VEH003 ----

        private static void CheckMotorCapabilities(IVehicleMotor motor, MidgardDriveVehicle chassis, List<ValidationIssue> issues)
        {
            var missing = MissingMotorCapabilities(motor);
            if (missing.Count == 0) return;
            issues.Add(new ValidationIssue(CoreRuleIds.MotorCapabilitiesMissing, ValidationSeverity.Info,
                $"The motor ({motor.GetType().Name}) does not provide: {string.Join(", ", missing)}. Features that need them " +
                "fall back to neutral values (no slip, asphalt, no self-righting).",
                motor as Object ?? chassis));
        }

        internal static List<string> MissingMotorCapabilities(IVehicleMotor motor) =>
            MotorCapabilities.Where(capability => !capability.type.IsInstanceOfType(motor)).Select(capability => capability.name).ToList();

        // ---- VEH005 ----

        private static void CheckMass(VehicleDefinition definition, List<ValidationIssue> issues)
        {
            if (definition.Mass > 1f) return;
            var sharing = SharedAssetUsage.DescribeSharing(definition, SharedAssetUsage.CountUsers(definition));
            issues.Add(new ValidationIssue(CoreRuleIds.MassAtDefault, ValidationSeverity.Warning,
                $"Mass is {Format(definition.Mass)} kg (the field default). The motor's torque and suspension expect a real car " +
                $"mass (1200-1800 kg), so the vehicle will behave erratically." + (sharing != null ? " " + sharing : string.Empty),
                definition, $"Set {Format(TypicalCarMass)} kg",
                () => ValidationFixes.SetFloat(definition, "mass", TypicalCarMass, "Set Vehicle Mass")));
        }

        // ---- VEH021 ----

        private static void CheckId(DefinitionAsset asset, List<ValidationIssue> issues)
        {
            if (asset.HasValidId) return;
            var suggested = SuggestId(asset.name);
            issues.Add(new ValidationIssue(CoreRuleIds.InvalidId, ValidationSeverity.Info,
                string.IsNullOrEmpty(asset.Id)
                    ? $"'{asset.name}' has no Id. Ids identify assets in save data and add-ons."
                    : $"Id '{asset.Id}' is not valid: use lowercase segments of a-z, 0-9 and _ separated by dots.",
                asset, $"Use '{suggested}'", () => ValidationFixes.SetString(asset, "id", suggested, "Set Asset Id")));
        }

        internal static string SuggestId(string assetName)
        {
            var builder = new StringBuilder();
            var lastWasSeparator = true;
            foreach (var character in (assetName ?? string.Empty).Trim().ToLowerInvariant())
            {
                if (character is >= 'a' and <= 'z' || character is >= '0' and <= '9')
                {
                    builder.Append(character);
                    lastWasSeparator = false;
                }
                else if (character == '.' && !lastWasSeparator)
                {
                    builder.Append('.');
                    lastWasSeparator = true;
                }
                else if (!lastWasSeparator)
                {
                    builder.Append('_');
                    lastWasSeparator = true;
                }
            }

            var id = builder.ToString().TrimEnd('_', '.');
            return string.IsNullOrEmpty(id) ? "asset" : id;
        }

        // ---- VEH006 / VEH018 / VEH019 / VEH020: the motor's own physics findings, shown with a rule id ----

        private static void CheckPhysicsFindings(WheelColliderVehicleMotor motor, List<ValidationIssue> issues)
        {
            var findings = new List<VehiclePhysicsIssue>();
            motor.CollectPhysicsIssues(findings);
            foreach (var finding in findings)
            {
                switch (finding.Code)
                {
                    case VehiclePhysicsIssueCode.AxleWithoutFrontWheels:
                    case VehiclePhysicsIssueCode.AxleWithoutRearWheels:
                    case VehiclePhysicsIssueCode.SteeringOnlyOnRearAxle:
                        issues.Add(new ValidationIssue(CoreRuleIds.ForwardAxis, ValidationSeverity.Warning,
                            finding.Message + " The vehicle drives along its blue (+Z) axis.", finding.Context ?? motor));
                        break;
                    case VehiclePhysicsIssueCode.AxleAmbiguousWheelPosition:
                        var wheel = finding.Context as VehicleWheelBinding;
                        var resolved = wheel != null ? motor.ResolveWheelAxle(wheel) : VehicleAxle.Front;
                        issues.Add(new ValidationIssue(CoreRuleIds.AxleAmbiguous, ValidationSeverity.Warning, finding.Message,
                            finding.Context ?? motor, wheel != null ? $"Set axle to {resolved}" : null,
                            wheel != null ? () => ValidationFixes.SetEnum(wheel, "axle", (int)resolved, "Set Wheel Axle") : null));
                        break;
                    case VehiclePhysicsIssueCode.AuthoredAxleDisagreesWithPosition:
                    case VehiclePhysicsIssueCode.NonSteeringFrontWheel:
                    case VehiclePhysicsIssueCode.SteeringRearWheel:
                    case VehiclePhysicsIssueCode.AntiRollAxleUnpaired:
                        issues.Add(new ValidationIssue(CoreRuleIds.AxleNote, Map(finding.Severity), finding.Message,
                            finding.Context ?? motor));
                        break;
                    case VehiclePhysicsIssueCode.FixedTimestepDiffersFromReference:
                    case VehiclePhysicsIssueCode.GravityDiffersFromReference:
                    case VehiclePhysicsIssueCode.SolverIterationsDifferFromReference:
                        issues.Add(new ValidationIssue(CoreRuleIds.PhysicsEnvironment, Map(finding.Severity),
                            finding.Message + " (Project Settings > Time / Physics; the product never changes them.)", motor));
                        break;
                    case VehiclePhysicsIssueCode.RigidbodyValueReplaced:   // VEH011, with a Fix
                    case VehiclePhysicsIssueCode.SuspensionFrequencyAboveTimestepCeiling:   // VEH009, with a Fix
                    case VehiclePhysicsIssueCode.None:
                        break;
                    default:
                        issues.Add(new ValidationIssue(CoreRuleIds.AxleNote, Map(finding.Severity), finding.Message,
                            finding.Context ?? motor));
                        break;
                }
            }
        }

        private static ValidationSeverity Map(VehiclePhysicsIssueSeverity severity) =>
            severity == VehiclePhysicsIssueSeverity.Warning ? ValidationSeverity.Warning : ValidationSeverity.Info;

        // ---- VEH007 ----

        private static void CheckAllWheelsSteer(WheelColliderVehicleMotor motor, VehicleWheelBinding[] wheels,
            List<ValidationIssue> issues)
        {
            if (wheels.Length < 2 || wheels.Any(wheel => !wheel.CanSteer)) return;
            var rear = wheels.Where(wheel => motor.ResolveWheelAxle(wheel) == VehicleAxle.Rear).ToArray();
            if (rear.Length == 0) return;
            issues.Add(new ValidationIssue(CoreRuleIds.AllWheelsSteer, ValidationSeverity.Warning,
                $"All {wheels.Length} wheels steer. The rear wheels turn against the steering (four-wheel steering), which " +
                "tightens the turning circle but makes the car twitchy. Use the Fix for front-wheel steering.",
                motor, "Steer with the front axle only", () =>
                {
                    foreach (var wheel in rear) ValidationFixes.SetBool(wheel, "canSteer", false, "Front-Axle Steering");
                }));
        }

        // ---- VEH009 ----

        private static void CheckSuspensionCeiling(WheelColliderVehicleMotor motor, VehicleWheelBinding[] wheels,
            List<ValidationIssue> issues)
        {
            if (!motor.SuspensionProfileEnabled) return;
            var ceiling = VehiclePhysicsEnvironment.CurrentMaxStableSuspensionFrequencyHz;
            AddCeiling(issues, motor, "Front axle", "frontAxleSuspension.frequencyHz", motor.FrontAxleSuspensionProfile.frequencyHz, ceiling);
            AddCeiling(issues, motor, "Rear axle", "rearAxleSuspension.frequencyHz", motor.RearAxleSuspensionProfile.frequencyHz, ceiling);
        }

        private static void AddCeiling(List<ValidationIssue> issues, Object target, string label, string path,
            float frequency, float ceiling)
        {
            if (frequency <= ceiling) return;
            var safe = Mathf.Floor(ceiling * 100f) / 100f;
            issues.Add(new ValidationIssue(CoreRuleIds.SuspensionAboveCeiling, ValidationSeverity.Warning,
                $"{label} frequency {Format(frequency)} Hz is above the ~{Format(ceiling)} Hz the {Format(Time.fixedDeltaTime)} s " +
                "physics timestep can simulate; the spring may oscillate and explode.",
                target, $"Set {Format(safe)} Hz", () => ValidationFixes.SetFloat(target, path, safe, "Limit Suspension Frequency")));
        }

        // ---- VEH010 ----

        private static void CheckWheelSuspensionReplaced(WheelColliderVehicleMotor motor, VehicleWheelBinding[] wheels,
            List<ValidationIssue> issues)
        {
            if (!motor.SuspensionProfileEnabled) return;
            foreach (var wheel in wheels)
            {
                if (!motor.TryGetDerivedWheelSuspension(wheel, out var report)) continue;
                var serializedWheel = new SerializedObject(wheel);
                var spring = serializedWheel.FindProperty("suspensionSpring").floatValue;
                var damper = serializedWheel.FindProperty("suspensionDamper").floatValue;
                if (Approximately(spring, report.Spring) && Approximately(damper, report.Damper)) continue;
                var source = report.Source == VehicleWheelSuspensionSource.WheelOverride
                    ? "its own override"
                    : $"the {report.Axle.ToString().ToLowerInvariant()} axle profile";
                issues.Add(new ValidationIssue(CoreRuleIds.WheelSuspensionReplaced, ValidationSeverity.Info,
                    $"Wheel '{wheel.name}': its spring ({Format(spring)} N/m) and damper ({Format(damper)} N·s/m) are replaced " +
                    $"at runtime by {source}: {Format(report.Spring)} N/m and {Format(report.Damper)} N·s/m.", wheel));
            }
        }

        private static bool Approximately(float a, float b) => Mathf.Abs(a - b) <= Mathf.Max(1f, Mathf.Abs(b) * 0.01f);

        // ---- VEH011 ----

        private static void CheckRigidbodyAuthority(WheelColliderVehicleMotor motor, List<ValidationIssue> issues)
        {
            var body = motor.GetComponent<Rigidbody>();
            foreach (var entry in motor.GetRigidbodyAuthority())
            {
                if (!entry.ReplacesAuthoredValue) continue;
                var fix = body != null ? RigidbodyFix(motor, body, entry.Property) : null;
                issues.Add(new ValidationIssue(CoreRuleIds.RigidbodyValueReplaced, ValidationSeverity.Info,
                    $"Rigidbody {Describe(entry.Property)}: {entry.AuthoredValue} is replaced at Play by {entry.AppliedValue} " +
                    $"({entry.Source}). Edit the source, not the Rigidbody.",
                    body != null ? body : (Object)motor, fix != null ? "Show runtime value on Rigidbody" : null, fix));
            }
        }

        private static System.Action RigidbodyFix(WheelColliderVehicleMotor motor, Rigidbody body, VehicleRigidbodyProperty property)
        {
            var chassis = motor.GetComponent<MidgardDriveVehicle>();
            switch (property)
            {
                case VehicleRigidbodyProperty.Mass:
                    if (chassis == null || chassis.Definition == null) return null;
                    return () => ValidationFixes.SetFloat(body, "m_Mass", chassis.Definition.Mass, "Match Rigidbody Mass");
                case VehicleRigidbodyProperty.Drag:
                    return () => ValidationFixes.SetFloat(body, "m_Drag", 0f, "Match Rigidbody Drag");
                case VehicleRigidbodyProperty.AngularDrag:
                    var angularDrag = new SerializedObject(motor).FindProperty("angularDrag").floatValue;
                    return () => ValidationFixes.SetFloat(body, "m_AngularDrag", angularDrag, "Match Rigidbody Angular Drag");
                case VehicleRigidbodyProperty.Interpolation:
                    return () => ValidationFixes.SetEnum(body, "m_Interpolate", (int)RigidbodyInterpolation.Interpolate, "Match Rigidbody Interpolation");
                case VehicleRigidbodyProperty.CollisionDetectionMode:
                    return () => ValidationFixes.SetEnum(body, "m_CollisionDetection", (int)CollisionDetectionMode.ContinuousDynamic, "Match Rigidbody Collision Detection");
                case VehicleRigidbodyProperty.Constraints:
                    return () => ValidationFixes.SetEnum(body, "m_Constraints", (int)RigidbodyConstraints.None, "Match Rigidbody Constraints");
                default:
                    return null;   // Center of mass and the chassis material are set at Play only; nothing to mirror safely.
            }
        }

        private static string Describe(VehicleRigidbodyProperty property) => property switch
        {
            VehicleRigidbodyProperty.Mass => "mass",
            VehicleRigidbodyProperty.Drag => "drag",
            VehicleRigidbodyProperty.AngularDrag => "angular drag",
            VehicleRigidbodyProperty.Interpolation => "interpolation",
            VehicleRigidbodyProperty.CollisionDetectionMode => "collision detection",
            VehicleRigidbodyProperty.Constraints => "constraints",
            VehicleRigidbodyProperty.CenterOfMass => "center of mass",
            VehicleRigidbodyProperty.ChassisPhysicMaterial => "chassis material",
            _ => property.ToString(),
        };

        // ---- VEH017 ----

        internal static bool TryDeriveFrontMassShare(float centerOfMassZ, float frontAxleZ, float rearAxleZ, out float share)
        {
            share = 0.5f;
            var wheelbase = frontAxleZ - rearAxleZ;
            if (wheelbase <= 0.01f) return false;
            share = Mathf.Clamp01((centerOfMassZ - rearAxleZ) / wheelbase);
            return true;
        }

        private static void CheckFrontMassShare(WheelColliderVehicleMotor motor, VehicleWheelBinding[] wheels,
            List<ValidationIssue> issues)
        {
            if (!motor.SuspensionProfileEnabled) return;
            var front = wheels.Where(wheel => motor.ResolveWheelAxle(wheel) == VehicleAxle.Front).ToArray();
            var rear = wheels.Where(wheel => motor.ResolveWheelAxle(wheel) == VehicleAxle.Rear).ToArray();
            if (front.Length == 0 || rear.Length == 0) return;

            var serializedMotor = new SerializedObject(motor);
            var centerOfMassZ = serializedMotor.FindProperty("centerOfMass").vector3Value.z;
            var authored = serializedMotor.FindProperty("frontAxleMassShare").floatValue;
            float AxleZ(VehicleWheelBinding[] axle) => axle.Average(wheel => motor.transform.InverseTransformPoint(wheel.transform.position).z);
            if (!TryDeriveFrontMassShare(centerOfMassZ, AxleZ(front), AxleZ(rear), out var derived)) return;
            var rounded = Mathf.Round(derived * 100f) / 100f;
            if (Mathf.Abs(rounded - authored) <= 0.1f) return;

            issues.Add(new ValidationIssue(CoreRuleIds.FrontMassShareMismatch, ValidationSeverity.Info,
                $"Front Mass Share is {Format(authored)}, but the center of mass sits at {Format(rounded)} of the wheelbase from " +
                "the rear axle. The axle springs are derived from the share, so the car may sit nose-down or tail-down.",
                motor, $"Use {Format(rounded)}", () => ValidationFixes.SetFloat(motor, "frontAxleMassShare", rounded, "Set Front Mass Share")));
        }

        // ---- VEH008 ----

        private static void CheckRideHeight(WheelColliderVehicleMotor motor, MidgardDriveVehicle chassis, VehicleWheelBinding[] wheels,
            List<ValidationIssue> issues)
        {
            foreach (var wheel in wheels)
            {
                if (!RideHeightProbe.TryMeasureMountHeight(chassis, wheel, out var mountHeight)) continue;
                var serializedWheel = new SerializedObject(wheel);
                var radius = serializedWheel.FindProperty("radius").floatValue;
                float travel, target;
                if (motor.TryGetDerivedWheelSuspension(wheel, out var report))
                {
                    travel = report.TravelDistance;
                    target = report.TargetPosition;
                }
                else
                {
                    travel = serializedWheel.FindProperty("suspensionDistance").floatValue;
                    target = serializedWheel.FindProperty("suspensionTargetPosition").floatValue;
                }

                // The body bottom is the ground the car would sit on: if the tyre at rest does not reach below it, the
                // body touches down before the springs carry the weight. (RideHeightValidation's second check, the tyre
                // inside the ground at full compression, only makes sense against real ground and is not used here.)
                var result = RideHeightValidation.Evaluate(mountHeight, radius, travel, target);
                if (!result.WheelReachesGroundAtRest)
                {
                    var reach = radius + travel * (1f - Mathf.Clamp01(target));
                    issues.Add(new ValidationIssue(CoreRuleIds.RideHeight, ValidationSeverity.Warning,
                        $"Wheel '{wheel.name}' does not reach below the chassis body at rest: its mount is {Format(mountHeight)} m above " +
                        $"the bottom of the body, but radius {Format(radius)} m plus the travel at rest only reach {Format(reach)} m. " +
                        "The car will rest on its body. Lower the wheel, use a larger radius or a longer travel.", wheel));
                }
            }
        }

        // ---- VEH012 / VEH013 / VEH014 / VEH015 / VEH016 ----

        private static void CheckWheelVisual(VehicleWheelBinding wheel, List<ValidationIssue> issues)
        {
            if (wheel.WheelVisual != null) return;
            var candidate = FindVisualCandidate(wheel);
            issues.Add(new ValidationIssue(CoreRuleIds.WheelVisualMissing, ValidationSeverity.Warning,
                $"Wheel '{wheel.name}' has no Wheel Visual, so the wheel mesh does not turn or follow the suspension.",
                wheel, candidate != null ? $"Use '{candidate.name}'" : null,
                candidate != null ? () => ValidationFixes.SetObject(wheel, "wheelVisual", candidate, "Assign Wheel Visual") : null));
        }

        internal static Transform FindVisualCandidate(VehicleWheelBinding wheel)
        {
            var named = wheel.transform.Find("Visual");
            if (named != null) return named;
            foreach (Transform child in wheel.transform)
            {
                if (child.GetComponentInChildren<Renderer>(true) != null) return child;
            }

            return null;
        }

        private static void CheckSteerAngles(WheelColliderVehicleMotor motor, List<ValidationIssue> issues)
        {
            var serializedMotor = new SerializedObject(motor);
            var low = serializedMotor.FindProperty("maxSteerAngleAtLowSpeed").floatValue;
            var high = serializedMotor.FindProperty("maxSteerAngleAtHighSpeed").floatValue;
            if (high <= low) return;
            issues.Add(new ValidationIssue(CoreRuleIds.HighSpeedSteerAboveLowSpeed, ValidationSeverity.Warning,
                $"Steer Angle at Top Speed ({Format(high)}°) is larger than at low speed ({Format(low)}°): the car steers more " +
                "sharply the faster it goes, which is unstable.",
                motor, $"Set {Format(low)}°",
                () => ValidationFixes.SetFloat(motor, "maxSteerAngleAtHighSpeed", low, "Limit High-Speed Steer Angle")));
        }

        private static void CheckTyreCurve(VehicleWheelBinding wheel, List<ValidationIssue> issues)
        {
            var serializedWheel = new SerializedObject(wheel);
            var extremum = serializedWheel.FindProperty("sidewaysExtremumSlip").floatValue;
            var asymptote = serializedWheel.FindProperty("sidewaysAsymptoteSlip").floatValue;
            if (asymptote > extremum) return;
            var corrected = extremum + 0.01f;
            issues.Add(new ValidationIssue(CoreRuleIds.TyreCurveDegenerate, ValidationSeverity.Error,
                $"Wheel '{wheel.name}': Sliding Slip ({Format(asymptote)}) must be above Peak Grip Slip ({Format(extremum)}), or the tyre " +
                "has no sliding range and grip behaves unpredictably.",
                wheel, $"Set Sliding Slip to {Format(corrected)}",
                () => ValidationFixes.SetFloat(wheel, "sidewaysAsymptoteSlip", corrected, "Fix Tyre Curve")));
        }

        // CheckDriftCurve (VEH015) and CheckDriftContainment (VEH016) moved, unchanged, to the PRO tier's
        // ProValidationRules with the Drift Profile they check.

        internal static string Format(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
