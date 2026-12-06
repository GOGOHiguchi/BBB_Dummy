using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>One wheel the Setup Vehicle wizard will build: where, on which axle and side, and its model if any.</summary>
    public readonly struct VehicleSetupWheel
    {
        public VehicleSetupWheel(Vector3 localPosition, VehicleAxle axle, bool isLeft, float radius, Transform visual = null)
        {
            LocalPosition = localPosition;
            Axle = axle == VehicleAxle.Rear ? VehicleAxle.Rear : VehicleAxle.Front;
            IsLeft = isLeft;
            Radius = radius;
            Visual = visual;
        }

        /// <summary>Wheel center in the vehicle root's local space.</summary>
        public Vector3 LocalPosition { get; }
        public VehicleAxle Axle { get; }
        public bool IsLeft { get; }
        public float Radius { get; }

        /// <summary>The wheel model to turn with the wheel, or null for a placeholder wheel.</summary>
        public Transform Visual { get; }
    }

    /// <summary>What to set up. Only <see cref="Target"/> and <see cref="Preset"/> are required.</summary>
    public sealed class VehicleSetupRequest
    {
        /// <summary>The empty GameObject or vehicle model to turn into a drivable vehicle (a scene or prefab-stage object).</summary>
        public GameObject Target;

        /// <summary>Starting values: definition, drivetrain, motor, wheels and body.</summary>
        public VehicleSetupPreset Preset;

        /// <summary>Project folder for the new Vehicle Definition asset.</summary>
        public string DefinitionFolder = "Assets";

        /// <summary>Adds the Input System driving component when that integration is installed.</summary>
        public bool AddInput;

        /// <summary>When the target has no model, builds a box body and cylinder wheels so the vehicle is visible.</summary>
        public bool CreatePlaceholderVisuals = true;

        /// <summary>Explicit wheels. Null: wheels are detected from the model, or laid out from the preset.</summary>
        public IList<VehicleSetupWheel> Wheels;
    }

    /// <summary>What the wizard built.</summary>
    public sealed class VehicleSetupResult
    {
        public bool Succeeded;
        public string Error;
        public MidgardDriveVehicle Chassis;
        public WheelColliderVehicleMotor Motor;
        public VehicleDefinition Definition;
        public string DefinitionPath;
        public readonly List<VehicleWheelBinding> Wheels = new List<VehicleWheelBinding>();
        public bool WheelsDetectedFromModel;
        public bool InputAdded;
        public readonly List<string> Notes = new List<string>();
    }

    /// <summary>
    /// The Setup Vehicle wizard: from an empty GameObject or a vehicle model to a drivable vehicle in one step. It adds
    /// the Rigidbody, the chassis collider, the Midgard Drive Vehicle and the Wheel Collider Vehicle Motor, builds one wheel
    /// object per wheel (Wheel Collider and Vehicle Wheel Binding, with the model's wheel as its visual), copies the
    /// preset's Vehicle Definition, applies the preset's drivetrain, motor and suspension values and, if asked, adds
    /// input. Every scene change is one Undo step. It never changes tags, layers or Project Settings.
    /// </summary>
    public static class VehicleSetup
    {
        internal const string UndoName = "Setup Vehicle";
        private static readonly string[] WheelWords = { "wheel", "tire", "tyre" };
        private static readonly string[] NotWheelWords = { "steer", "spare", "well", "arch" };

        /// <summary>The presets in the project, by <see cref="VehicleSetupPreset.Order"/> then name: the first is the default.</summary>
        public static List<VehicleSetupPreset> FindPresets() =>
            AssetDatabase.FindAssets("t:" + nameof(VehicleSetupPreset))
                .Select(guid => AssetDatabase.LoadAssetAtPath<VehicleSetupPreset>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(preset => preset != null)
                .OrderBy(preset => preset.Order)
                .ThenBy(preset => preset.name, StringComparer.Ordinal)
                .ToList();

        /// <summary>Why the target cannot be set up, or null when it can.</summary>
        public static string CheckTarget(GameObject target)
        {
            if (target == null) return "Select a GameObject in the scene.";
            if (EditorUtility.IsPersistent(target)) return "Open the prefab (or place it in a scene) before setting it up.";
            if (target.GetComponentsInChildren<VehicleWheelBinding>(true).Length > 0)
            {
                return $"'{target.name}' already has wheels. Edit them in the Midgard Drive Vehicle Inspector.";
            }

            return null;
        }

        /// <summary>
        /// Finds the wheel models under <paramref name="target"/>: objects whose name contains Wheel, Tire or Tyre and that
        /// draw a mesh. Returns an empty list (and a reason) when the model has no recognizable front and rear wheels.
        /// </summary>
        public static List<VehicleSetupWheel> DetectWheels(GameObject target, out string note)
        {
            var wheels = new List<VehicleSetupWheel>();
            note = null;
            if (target == null) return wheels;

            var root = target.transform;
            var candidates = new List<Transform>();
            foreach (var transform in target.GetComponentsInChildren<Transform>(true))
            {
                if (transform == root || !IsWheelName(transform.name)) continue;
                if (candidates.Any(candidate => transform.IsChildOf(candidate))) continue;
                if (transform.GetComponentsInChildren<Renderer>(true).Length == 0) continue;
                candidates.RemoveAll(candidate => candidate.IsChildOf(transform));
                candidates.Add(transform);
            }

            if (candidates.Count == 0)
            {
                note = "No wheel model found (no child named Wheel, Tire or Tyre with a mesh).";
                return wheels;
            }

            var measured = candidates
                .Select(candidate => (transform: candidate, bounds: LocalBounds(root, candidate.GetComponentsInChildren<Renderer>(true))))
                .ToList();
            var midZ = (measured.Max(item => item.bounds.center.z) + measured.Min(item => item.bounds.center.z)) * 0.5f;
            var midX = (measured.Max(item => item.bounds.center.x) + measured.Min(item => item.bounds.center.x)) * 0.5f;
            foreach (var (transform, bounds) in measured)
            {
                var radius = Mathf.Max(bounds.extents.y, bounds.extents.z);
                var axle = bounds.center.z >= midZ ? VehicleAxle.Front : VehicleAxle.Rear;
                wheels.Add(new VehicleSetupWheel(bounds.center, axle, bounds.center.x < midX, radius, transform));
            }

            if (wheels.All(wheel => wheel.Axle == VehicleAxle.Front) || wheels.All(wheel => wheel.Axle == VehicleAxle.Rear))
            {
                note = $"Found {wheels.Count} wheel model(s), but not on two axles.";
                wheels.Clear();
            }

            return wheels;
        }

        /// <summary>The preset's four-wheel layout, with the vehicle root at ground level.</summary>
        public static List<VehicleSetupWheel> LayoutFromPreset(VehicleSetupPreset preset)
        {
            var halfTrack = preset.Track * 0.5f;
            var halfBase = preset.Wheelbase * 0.5f;
            var height = preset.WheelRadius;
            return new List<VehicleSetupWheel>
            {
                new VehicleSetupWheel(new Vector3(-halfTrack, height, halfBase), VehicleAxle.Front, true, preset.WheelRadius),
                new VehicleSetupWheel(new Vector3(halfTrack, height, halfBase), VehicleAxle.Front, false, preset.WheelRadius),
                new VehicleSetupWheel(new Vector3(-halfTrack, height, -halfBase), VehicleAxle.Rear, true, preset.WheelRadius),
                new VehicleSetupWheel(new Vector3(halfTrack, height, -halfBase), VehicleAxle.Rear, false, preset.WheelRadius),
            };
        }

        /// <summary>True when the Input System integration is in the project, so <see cref="VehicleSetupRequest.AddInput"/> can work.</summary>
        public static bool CanAddInput =>
            VehicleModuleCatalog.Installed.ContainsKey(VehicleModuleCatalog.InputSystemId);

        /// <summary>Builds the vehicle. All scene changes are grouped into one Undo step named "Setup Vehicle".</summary>
        public static VehicleSetupResult Run(VehicleSetupRequest request)
        {
            var result = new VehicleSetupResult();
            if (request == null) return Fail(result, "No setup request.");
            var target = request.Target;
            var problem = CheckTarget(target);
            if (problem != null) return Fail(result, problem);
            var preset = request.Preset;
            if (preset == null) return Fail(result, "Choose a preset.");
            if (preset.Definition == null) return Fail(result, $"Preset '{preset.DisplayName}' has no Vehicle Definition.");
            var folder = string.IsNullOrEmpty(request.DefinitionFolder) ? "Assets" : request.DefinitionFolder.TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(folder)) return Fail(result, $"Folder '{folder}' does not exist in the project.");

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);
            var group = Undo.GetCurrentGroup();

            var root = target.transform;
            var bodyRenderers = BodyRenderers(target).ToArray();
            var wheelSpecs = request.Wheels != null ? request.Wheels.ToList() : null;
            if (wheelSpecs == null)
            {
                wheelSpecs = DetectWheels(target, out var detectNote);
                result.WheelsDetectedFromModel = wheelSpecs.Count > 0;
                if (wheelSpecs.Count == 0)
                {
                    if (bodyRenderers.Length > 0 && detectNote != null) result.Notes.Add(detectNote + " Used the preset's wheel layout.");
                    wheelSpecs = LayoutFromPreset(preset);
                }
            }

            if (wheelSpecs.Count < 2) return Fail(result, "A vehicle needs at least two wheels.");
            var hasModel = bodyRenderers.Length > 0 || wheelSpecs.Any(wheel => wheel.Visual != null);

            // Body: the chassis box around the model, or the preset's box for an empty object.
            var axleHeight = wheelSpecs.Average(wheel => wheel.LocalPosition.y);
            Bounds bodyBounds;
            if (bodyRenderers.Length > 0)
            {
                bodyBounds = LocalBounds(root, bodyRenderers);
                var bottom = Mathf.Max(bodyBounds.min.y, axleHeight);
                var top = Mathf.Max(bodyBounds.max.y, bottom + 0.1f);
                bodyBounds.SetMinMax(new Vector3(bodyBounds.min.x, bottom, bodyBounds.min.z), new Vector3(bodyBounds.max.x, top, bodyBounds.max.z));
            }
            else
            {
                var size = preset.BodySize;
                bodyBounds = new Bounds(new Vector3(0f, preset.GroundClearance + size.y * 0.5f, 0f), size);
            }

            Transform visualRoot = null;
            if (!hasModel && request.CreatePlaceholderVisuals)
            {
                visualRoot = CreatePlaceholderBody(root, bodyBounds);
            }
            else if (bodyRenderers.Length > 0)
            {
                visualRoot = FindSingleVisualChild(root, bodyRenderers);
            }

            // Components on the root (existing ones are kept and configured).
            var body = GetOrAdd<Rigidbody>(target);
            var chassisCollider = target.GetComponents<Collider>().FirstOrDefault(collider => !(collider is WheelCollider) && !collider.isTrigger);
            if (chassisCollider == null)
            {
                var box = Undo.AddComponent<BoxCollider>(target);
                box.center = bodyBounds.center;
                box.size = bodyBounds.size;
                chassisCollider = box;
            }

            var chassis = GetOrAdd<MidgardDriveVehicle>(target);
            var motor = GetOrAdd<WheelColliderVehicleMotor>(target);

            // Wheels.
            var frontAxle = wheelSpecs.Where(wheel => wheel.Axle == VehicleAxle.Front).ToList();
            var rearAxle = wheelSpecs.Where(wheel => wheel.Axle == VehicleAxle.Rear).ToList();
            var bindings = new List<VehicleWheelBinding>();
            foreach (var spec in wheelSpecs)
            {
                var axleWheels = spec.Axle == VehicleAxle.Front ? frontAxle : rearAxle;
                var name = WheelName(spec, axleWheels);
                bindings.Add(CreateWheel(root, name, spec, preset, request.CreatePlaceholderVisuals && !hasModel));
            }

            // Definition: a copy of the preset's, so tuning this vehicle never changes the preset or another vehicle.
            var definition = CopyDefinition(preset.Definition, folder, target.name);
            result.Definition = definition;
            result.DefinitionPath = AssetDatabase.GetAssetPath(definition);
            result.Notes.Add($"Created {result.DefinitionPath}. Undo removes the vehicle setup but keeps this asset.");

            var serializedChassis = new SerializedObject(chassis);
            serializedChassis.FindProperty("definition").objectReferenceValue = definition;
            if (visualRoot != null) serializedChassis.FindProperty("visualRoot").objectReferenceValue = visualRoot;
            serializedChassis.ApplyModifiedProperties();

            ConfigureMotor(motor, chassis, body, chassisCollider, bindings, preset, wheelSpecs);
            AlignAuthoredValues(motor, body, definition, preset, bindings);

            if (request.AddInput)
            {
                if (VehicleModuleCatalog.Installed.TryGetValue(VehicleModuleCatalog.InputSystemId, out var input))
                {
                    if (!input.IsEnabledOn(chassis)) input.Enable(chassis);
                    result.InputAdded = true;
                }
                else
                {
                    result.Notes.Add("Input System integration not installed: drive the vehicle from a script with MidgardDriveVehicle.ApplyMotorInput.");
                }
            }

            Undo.CollapseUndoOperations(group);

            result.Succeeded = true;
            result.Chassis = chassis;
            result.Motor = motor;
            result.Wheels.AddRange(bindings);
            return result;
        }

        // ---- wheels ----

        private static VehicleWheelBinding CreateWheel(Transform root, string name, VehicleSetupWheel spec, VehicleSetupPreset preset,
            bool placeholder)
        {
            var suspension = spec.Axle == VehicleAxle.Front ? preset.FrontAxleSuspension : preset.RearAxleSuspension;
            var radius = spec.Radius > 0.01f ? spec.Radius : preset.WheelRadius;

            // The suspension hangs below the mount: raise the mount by the sag at rest so the wheel settles where the model shows it.
            var sag = suspension.travelDistance * (1f - Mathf.Clamp01(suspension.targetPosition));
            var wheelObject = new GameObject(name);
            wheelObject.transform.SetParent(root, false);
            wheelObject.transform.localPosition = spec.LocalPosition + Vector3.up * sag;
            Undo.RegisterCreatedObjectUndo(wheelObject, UndoName);

            Transform visual = null;
            Vector3 rotationOffset = Vector3.zero;
            if (spec.Visual != null)
            {
                // A pivot at the wheel's center turns with the WheelCollider; the model keeps its own pose under it.
                var pivot = new GameObject("Visual");
                pivot.transform.SetParent(wheelObject.transform, false);
                pivot.transform.position = root.TransformPoint(spec.LocalPosition);
                Undo.RegisterCreatedObjectUndo(pivot, UndoName);
                Undo.SetTransformParent(spec.Visual, pivot.transform, UndoName);
                visual = pivot.transform;
            }
            else if (placeholder)
            {
                var cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(cylinder.GetComponent<Collider>());
                cylinder.name = "Visual";
                cylinder.transform.SetParent(wheelObject.transform, false);
                cylinder.transform.localScale = new Vector3(radius * 2f, preset.WheelWidth * 0.5f, radius * 2f);
                rotationOffset = new Vector3(0f, 0f, 90f);
                cylinder.transform.localRotation = Quaternion.Euler(rotationOffset);
                Undo.RegisterCreatedObjectUndo(cylinder, UndoName);
                visual = cylinder.transform;
            }

            var collider = Undo.AddComponent<WheelCollider>(wheelObject);
            var binding = Undo.AddComponent<VehicleWheelBinding>(wheelObject);
            var serializedWheel = new SerializedObject(binding);
            serializedWheel.FindProperty("wheelCollider").objectReferenceValue = collider;
            serializedWheel.FindProperty("wheelVisual").objectReferenceValue = visual;
            serializedWheel.FindProperty("visualRotationOffset").vector3Value = rotationOffset;
            serializedWheel.FindProperty("axle").intValue = (int)spec.Axle;
            serializedWheel.FindProperty("canSteer").boolValue = spec.Axle == VehicleAxle.Front;
            serializedWheel.FindProperty("canDrive").boolValue = Drives(preset.Drive, spec.Axle);
            serializedWheel.FindProperty("canBrake").boolValue = true;
            serializedWheel.FindProperty("radius").floatValue = radius;
            serializedWheel.FindProperty("wheelMass").floatValue = preset.WheelMass;
            serializedWheel.FindProperty("forwardFrictionStiffness").floatValue = preset.ForwardFrictionStiffness;
            // The rear tyres get Rear Sideways Grip x Sideways Grip (1 = the same on both axles).
            serializedWheel.FindProperty("sidewaysFrictionStiffness").floatValue = RearSidewaysGrip(preset.SidewaysFrictionStiffness,
                preset.RearSidewaysGripScale, spec.Axle);
            serializedWheel.FindProperty("suspensionDistance").floatValue = suspension.travelDistance;
            serializedWheel.FindProperty("suspensionTargetPosition").floatValue = suspension.targetPosition;
            serializedWheel.ApplyModifiedProperties();
            return binding;
        }

        /// <summary>A wheel's sideways grip from the preset: the rear axle's times its scale.</summary>
        internal static float RearSidewaysGrip(float sideways, float rearScale, VehicleAxle axle) =>
            axle == VehicleAxle.Rear ? sideways * Mathf.Max(0.1f, rearScale) : sideways;

        internal static bool Drives(VehicleDriveLayout drive, VehicleAxle axle) => drive switch
        {
            VehicleDriveLayout.FrontWheelDrive => axle == VehicleAxle.Front,
            VehicleDriveLayout.RearWheelDrive => axle == VehicleAxle.Rear,
            VehicleDriveLayout.AllWheelDrive => true,
            VehicleDriveLayout.None => false,
            _ => throw new ArgumentOutOfRangeException(nameof(drive), drive, null),
        };

        private static string WheelName(VehicleSetupWheel spec, List<VehicleSetupWheel> axleWheels)
        {
            var axle = spec.Axle == VehicleAxle.Front ? "Front" : "Rear";
            var sameSide = axleWheels.Where(wheel => wheel.IsLeft == spec.IsLeft).OrderBy(wheel => wheel.LocalPosition.z).ToList();
            var side = spec.IsLeft ? "Left" : "Right";
            return sameSide.Count <= 1 ? $"Wheel {axle} {side}" : $"Wheel {axle} {side} {sameSide.IndexOf(spec) + 1}";
        }

        private static bool IsWheelName(string name)
        {
            var lower = name.ToLowerInvariant();
            return WheelWords.Any(lower.Contains) && !NotWheelWords.Any(lower.Contains);
        }

        // ---- body ----

        private static IEnumerable<Renderer> BodyRenderers(GameObject target)
        {
            var root = target.transform;
            foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
            {
                var isWheel = false;
                for (var transform = renderer.transform; transform != null && transform != root; transform = transform.parent)
                {
                    if (IsWheelName(transform.name))
                    {
                        isWheel = true;
                        break;
                    }
                }

                if (!isWheel) yield return renderer;
            }
        }

        private static Transform CreatePlaceholderBody(Transform root, Bounds bounds)
        {
            var bodyObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(bodyObject.GetComponent<Collider>());
            bodyObject.name = "Body";
            bodyObject.transform.SetParent(root, false);
            bodyObject.transform.localPosition = bounds.center;
            bodyObject.transform.localScale = bounds.size;
            Undo.RegisterCreatedObjectUndo(bodyObject, UndoName);
            return bodyObject.transform;
        }

        private static Transform FindSingleVisualChild(Transform root, Renderer[] bodyRenderers)
        {
            Transform found = null;
            foreach (var renderer in bodyRenderers)
            {
                var child = renderer.transform;
                while (child.parent != null && child.parent != root) child = child.parent;
                if (child == root) return null;
                if (found == null) found = child;
                else if (found != child) return null;
            }

            return found;
        }

        internal static Bounds LocalBounds(Transform root, IEnumerable<Renderer> renderers)
        {
            var any = false;
            var bounds = new Bounds();
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                Bounds local;
                Transform space;
                if (renderer is MeshRenderer && renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)
                {
                    local = filter.sharedMesh.bounds;
                    space = renderer.transform;
                }
                else if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
                {
                    local = skinned.sharedMesh.bounds;
                    space = renderer.transform;
                }
                else
                {
                    local = renderer.bounds;
                    space = null;
                }

                for (var corner = 0; corner < 8; corner++)
                {
                    var point = new Vector3(
                        (corner & 1) == 0 ? local.min.x : local.max.x,
                        (corner & 2) == 0 ? local.min.y : local.max.y,
                        (corner & 4) == 0 ? local.min.z : local.max.z);
                    var world = space != null ? space.TransformPoint(point) : point;
                    var inRoot = root.InverseTransformPoint(world);
                    if (!any)
                    {
                        bounds = new Bounds(inRoot, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(inRoot);
                    }
                }
            }

            return bounds;
        }

        // ---- definition and motor ----

        private static VehicleDefinition CopyDefinition(VehicleDefinition template, string folder, string vehicleName)
        {
            var fileName = SafeFileName(vehicleName) + " Definition.asset";
            var path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + fileName);
            var copy = Object.Instantiate(template);
            copy.name = Path.GetFileNameWithoutExtension(path);
            var serializedCopy = new SerializedObject(copy);
            serializedCopy.FindProperty("id").stringValue = "vehicle." + SafeId(vehicleName);
            serializedCopy.FindProperty("displayName").stringValue = vehicleName;
            serializedCopy.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(copy, path);
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<VehicleDefinition>(path);
        }

        private static void ConfigureMotor(WheelColliderVehicleMotor motor, MidgardDriveVehicle chassis, Rigidbody body, Collider chassisCollider,
            List<VehicleWheelBinding> bindings, VehicleSetupPreset preset, List<VehicleSetupWheel> specs)
        {
            var frontZ = specs.Where(wheel => wheel.Axle == VehicleAxle.Front).Average(wheel => wheel.LocalPosition.z);
            var rearSpecs = specs.Where(wheel => wheel.Axle == VehicleAxle.Rear).ToList();
            var rearZ = rearSpecs.Count > 0 ? rearSpecs.Average(wheel => wheel.LocalPosition.z) : frontZ;
            var centerX = specs.Average(wheel => wheel.LocalPosition.x);
            var axleHeight = specs.Average(wheel => wheel.LocalPosition.y);
            var share = preset.FrontAxleMassShare;
            // The center of mass sits where the axle shares put it, so the derived springs level the car.
            var centerOfMass = new Vector3(centerX, axleHeight + preset.CenterOfMassAboveAxle, Mathf.Lerp(rearZ, frontZ, share));

            var serializedMotor = new SerializedObject(motor);
            serializedMotor.FindProperty("body").objectReferenceValue = body;
            serializedMotor.FindProperty("chassisCollider").objectReferenceValue = chassisCollider;
            serializedMotor.FindProperty("combatVehicle").objectReferenceValue = chassis;
            var wheels = serializedMotor.FindProperty("wheels");
            wheels.arraySize = bindings.Count;
            for (var index = 0; index < bindings.Count; index++)
            {
                wheels.GetArrayElementAtIndex(index).objectReferenceValue = bindings[index];
            }

            serializedMotor.FindProperty("motorTorqueFactor").floatValue = preset.MotorTorqueFactor;
            serializedMotor.FindProperty("brakeTorqueFactor").floatValue = preset.BrakeTorqueFactor;
            serializedMotor.FindProperty("maxSteerAngleAtLowSpeed").floatValue = preset.MaxSteerAngleAtLowSpeed;
            serializedMotor.FindProperty("maxSteerAngleAtHighSpeed").floatValue = preset.MaxSteerAngleAtHighSpeed;
            serializedMotor.FindProperty("steerAngleResponse").floatValue = preset.SteerAngleResponse;
            serializedMotor.FindProperty("angularDrag").floatValue = preset.AngularDrag;
            serializedMotor.FindProperty("antiRollStiffness").floatValue = preset.AntiRollStiffness;
            serializedMotor.FindProperty("extraDownforce").floatValue = preset.ExtraDownforce;
            serializedMotor.FindProperty("driftGripFloor").floatValue = preset.DriftGripFloor;
            // The steering limit's shape and the handbrake's brake shares
            serializedMotor.FindProperty("steerSpeedCurve").floatValue = preset.SteerSpeedCurve;
            serializedMotor.FindProperty("handbrakeBrakeScale").floatValue = preset.HandbrakeBrakeScale;
            serializedMotor.FindProperty("handbrakeFrontBrakeShare").floatValue = preset.HandbrakeFrontBrakeShare;
            serializedMotor.FindProperty("centerOfMass").vector3Value = centerOfMass;
            serializedMotor.FindProperty("suspensionProfileEnabled").boolValue = true;
            serializedMotor.FindProperty("frontAxleMassShare").floatValue = share;
            WriteProfile(serializedMotor.FindProperty("frontAxleSuspension"), preset.FrontAxleSuspension);
            WriteProfile(serializedMotor.FindProperty("rearAxleSuspension"), preset.RearAxleSuspension);
            serializedMotor.ApplyModifiedProperties();
        }

        /// <summary>
        /// The motor writes the Rigidbody and derives each wheel's spring from the axle profile when the game starts. Writing
        /// those effective values on the components too means the Inspector shows what will run, and a new vehicle reads
        /// "Setup status: ready" instead of a list of "replaced at runtime" notes.
        /// </summary>
        private static void AlignAuthoredValues(WheelColliderVehicleMotor motor, Rigidbody body, VehicleDefinition definition,
            VehicleSetupPreset preset, List<VehicleWheelBinding> bindings)
        {
            Undo.RecordObject(body, UndoName);
            body.mass = Mathf.Max(0.01f, definition.Mass);
#if UNITY_6000_0_OR_NEWER
            body.angularDamping = preset.AngularDrag;
#else
            body.angularDrag = preset.AngularDrag;
#endif
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.centerOfMass = new SerializedObject(motor).FindProperty("centerOfMass").vector3Value;

            foreach (var wheel in bindings)
            {
                if (!motor.TryGetDerivedWheelSuspension(wheel, out var report)) continue;
                var serializedWheel = new SerializedObject(wheel);
                serializedWheel.FindProperty("suspensionSpring").floatValue = report.Spring;
                serializedWheel.FindProperty("suspensionDamper").floatValue = report.Damper;
                serializedWheel.FindProperty("suspensionDistance").floatValue = report.TravelDistance;
                serializedWheel.FindProperty("suspensionTargetPosition").floatValue = report.TargetPosition;
                serializedWheel.ApplyModifiedProperties();
            }
        }

        private static void WriteProfile(SerializedProperty property, AxleSuspensionProfile profile)
        {
            property.FindPropertyRelative(nameof(AxleSuspensionProfile.frequencyHz)).floatValue = profile.frequencyHz;
            property.FindPropertyRelative(nameof(AxleSuspensionProfile.dampingRatio)).floatValue = profile.dampingRatio;
            property.FindPropertyRelative(nameof(AxleSuspensionProfile.travelDistance)).floatValue = profile.travelDistance;
            property.FindPropertyRelative(nameof(AxleSuspensionProfile.targetPosition)).floatValue = profile.targetPosition;
            property.FindPropertyRelative(nameof(AxleSuspensionProfile.forceAppPointDistance)).floatValue = profile.forceAppPointDistance;
            property.FindPropertyRelative(nameof(AxleSuspensionProfile.wheelDampingRate)).floatValue = profile.wheelDampingRate;
        }

        /// <summary>A file name made from <paramref name="name"/> (invalid characters become underscores).</summary>
        public static string SafeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var cleaned = new string((name ?? string.Empty).Select(character => invalid.Contains(character) ? '_' : character).ToArray()).Trim();
            return string.IsNullOrEmpty(cleaned) ? "Vehicle" : cleaned;
        }

        /// <summary>A lowercase asset id made from <paramref name="name"/> (letters and digits, others become underscores).</summary>
        public static string SafeId(string name)
        {
            var builder = new StringBuilder();
            foreach (var character in (name ?? string.Empty).ToLowerInvariant())
            {
                builder.Append(char.IsLetterOrDigit(character) && character < 128 ? character : '_');
            }

            var id = builder.ToString().Trim('_');
            return string.IsNullOrEmpty(id) ? "vehicle" : id;
        }

        // GetComponent returns a "fake null" in the Editor, so the null check has to be Unity's, not the ?? operator.
        private static T GetOrAdd<T>(GameObject gameObject) where T : Component
        {
            var existing = gameObject.GetComponent<T>();
            return existing != null ? existing : Undo.AddComponent<T>(gameObject);
        }

        private static VehicleSetupResult Fail(VehicleSetupResult result, string error)
        {
            result.Succeeded = false;
            result.Error = error;
            return result;
        }
    }
}
