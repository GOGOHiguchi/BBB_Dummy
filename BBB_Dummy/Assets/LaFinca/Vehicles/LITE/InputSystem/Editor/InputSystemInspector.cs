using System;
using System.Collections.Generic;
using System.Linq;
using LaFinca.Vehicles.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using static LaFinca.Vehicles.Editor.FieldTier;
using Object = UnityEngine.Object;

namespace LaFinca.Vehicles.InputSystem.Editor
{
    /// <summary>Field census of the Input System integration.</summary>
    internal sealed class InputSystemFieldCensus : FieldCensusProvider
    {
        public override void Register(FieldCensusBuilder builder)
        {
            builder.For<VehicleLocomotionInputReader>("Vehicle Locomotion Input Reader")
                .Add("chassis", FieldTier.Internal, "References", "Midgard Drive Vehicle", "Found on this GameObject.")
                .Add("accelerateAction", Beginner, "Actions", "Accelerate",
                    "Throttle action, 0 to 1 (Button or Axis). Required.")
                .Add("brakeAction", Beginner, "Actions", "Brake / Reverse",
                    "Brake action, 0 to 1 (Button or Axis). Held at a stop it reverses, if Allow Reverse is on. Required.")
                .Add("steerAction", Beginner, "Actions", "Steer", "Steering action, -1 (left) to 1 (right). Required.")
                .Add("handbrakeAction", Normal, "Actions", "Handbrake", "Optional handbrake action, 0 to 1.")
                .Add("allowReverse", Normal, "Driving", "Allow Reverse",
                    "Holding Brake while stopped drives backwards. Off: Brake only brakes.");
        }
    }

    /// <summary>Stable ids of the Input System rules. Only ever appended.</summary>
    public static class InputSystemRuleIds
    {
        public const string RequiredActionMissing = "INP001";
        public const string OptionalActionMissing = "INP002";
        public const string ReaderWithoutChassis = "INP003";
    }

    /// <summary>
    /// Input rules ("input action not found"): the reader disables itself on Play when Accelerate, Brake or Steer do
    /// not resolve, so the Inspector says it first. The Fix points the missing actions at the package's default asset.
    /// </summary>
    internal sealed class InputSystemValidationRules : VehicleValidationProvider
    {
        /// <summary>GUID of LaFincaVehicleDefaultActions.inputactions, shipped with the integration.</summary>
        internal const string DefaultActionsGuid = "1812c65bd6c44917af86e453ea7c96a9";

        private static readonly (string path, string action, bool required)[] Actions =
        {
            ("accelerateAction", "Accelerate", true),
            ("brakeAction", "Brake", true),
            ("steerAction", "Steer", true),
            ("handbrakeAction", "Handbrake", false),
        };

        public override void ValidateObject(Object target, List<ValidationIssue> issues)
        {
            if (!(target is VehicleLocomotionInputReader reader)) return;
            var serializedReader = new SerializedObject(reader);

            if (serializedReader.FindProperty("chassis").objectReferenceValue == null && reader.GetComponent<MidgardDriveVehicle>() == null)
            {
                issues.Add(new ValidationIssue(InputSystemRuleIds.ReaderWithoutChassis, ValidationSeverity.Error,
                    "No Midgard Drive Vehicle to drive: the reader disables itself on Play. Put it on the vehicle root or assign Midgard Drive Vehicle.",
                    reader));
            }

            var defaults = LoadDefaultReferences();
            var missingRequired = Actions.Where(item => item.required && !Resolves(serializedReader, item.path)).ToList();
            if (missingRequired.Count > 0)
            {
                issues.Add(new ValidationIssue(InputSystemRuleIds.RequiredActionMissing, ValidationSeverity.Error,
                    $"Action(s) not found: {string.Join(", ", missingRequired.Select(item => item.action))}. The reader disables " +
                    "itself on Play and the vehicle does not respond.",
                    reader, defaults.Count > 0 ? "Use the default actions" : null,
                    defaults.Count > 0 ? () => AssignDefaults(reader, missingRequired.Select(item => (item.path, item.action)), defaults) : null));
            }

            var handbrake = Actions.First(item => !item.required);
            if (!Resolves(serializedReader, handbrake.path) && defaults.ContainsKey(handbrake.action))
            {
                issues.Add(new ValidationIssue(InputSystemRuleIds.OptionalActionMissing, ValidationSeverity.Info,
                    "No Handbrake action: the handbrake and drift are not available to the player.",
                    reader, "Use the default Handbrake action",
                    () => AssignDefaults(reader, new[] { (handbrake.path, handbrake.action) }, defaults)));
            }
        }

        private static bool Resolves(SerializedObject reader, string path)
        {
            var reference = reader.FindProperty(path).objectReferenceValue as InputActionReference;
            return reference != null && reference.action != null;
        }

        /// <summary>The InputActionReference sub-assets of the default asset, by action name.</summary>
        internal static Dictionary<string, InputActionReference> LoadDefaultReferences()
        {
            var path = AssetDatabase.GUIDToAssetPath(DefaultActionsGuid);
            var result = new Dictionary<string, InputActionReference>();
            if (string.IsNullOrEmpty(path)) return result;
            foreach (var reference in AssetDatabase.LoadAllAssetsAtPath(path).OfType<InputActionReference>())
            {
                if (reference.action != null && !result.ContainsKey(reference.action.name)) result.Add(reference.action.name, reference);
            }

            return result;
        }

        private static void AssignDefaults(VehicleLocomotionInputReader reader, IEnumerable<(string path, string action)> items,
            Dictionary<string, InputActionReference> defaults)
        {
            foreach (var (path, action) in items)
            {
                if (defaults.TryGetValue(action, out var reference))
                {
                    ValidationFixes.SetObject(reader, path, reference, "Assign Default Input Actions");
                }
            }
        }
    }

    /// <summary>The Input System module for the hub: enabled when the vehicle has a locomotion reader.</summary>
    internal sealed class InputSystemModuleDescriptor : VehicleModuleDescriptor
    {
        public override string Id => VehicleModuleCatalog.InputSystemId;

        public override bool IsEnabledOn(MidgardDriveVehicle chassis) => chassis.GetComponent<VehicleLocomotionInputReader>() != null;

        public override Object Enable(MidgardDriveVehicle chassis)
        {
            var reader = Undo.AddComponent<VehicleLocomotionInputReader>(chassis.gameObject);
            var defaults = InputSystemValidationRules.LoadDefaultReferences();
            if (defaults.Count > 0)
            {
                defaults.TryGetValue("Accelerate", out var accelerate);
                defaults.TryGetValue("Brake", out var brake);
                defaults.TryGetValue("Steer", out var steer);
                defaults.TryGetValue("Handbrake", out var handbrake);
                var serializedReader = new SerializedObject(reader);
                serializedReader.FindProperty("chassis").objectReferenceValue = chassis;
                serializedReader.FindProperty("accelerateAction").objectReferenceValue = accelerate;
                serializedReader.FindProperty("brakeAction").objectReferenceValue = brake;
                serializedReader.FindProperty("steerAction").objectReferenceValue = steer;
                serializedReader.FindProperty("handbrakeAction").objectReferenceValue = handbrake;
                serializedReader.ApplyModifiedProperties();
            }

            return reader;
        }

        public override Object GetConfigurationTarget(MidgardDriveVehicle chassis) => chassis.GetComponent<VehicleLocomotionInputReader>();

        /// <summary>
        /// The Input tab: one card per input component of the product, found by its "Midgard Drive/Input System/" menu
        /// path (this reader, and the readers an add-on ships), each with its actions and their keys and buttons.
        /// </summary>
        public override IEnumerable<VehicleHubFeature> GetHubFeatures(MidgardDriveVehicle chassis)
        {
            var order = 10;
            foreach (var type in InputHubCards.InputComponentTypes())
            {
                var isLocomotion = type == typeof(VehicleLocomotionInputReader);
                yield return new VehicleHubFeature("Input", InputHubCards.MenuName(type), InputHubCards.Describe(type), type, isLocomotion ? 0 : order++)
                {
                    OnAdded = (vehicle, added) =>
                    {
                        if (added is VehicleLocomotionInputReader reader) InputHubCards.SetChassis(reader, vehicle);
                        InputHubCards.AssignDefaultActions(added);
                    },
                    BuildBody = (vehicle, component) => InputHubCards.Body(component),
                };
            }
        }

        public override void AppendDebugRows(MidgardDriveVehicle chassis, List<KeyValuePair<string, string>> rows)
        {
            var reader = chassis.GetComponent<VehicleLocomotionInputReader>();
            if (reader == null) return;
            var input = reader.enabled ? reader.ReadMotorInput() : default;
            rows.Add(new KeyValuePair<string, string>("Input source",
                reader.enabled ? "Vehicle Locomotion Input Reader" : "Vehicle Locomotion Input Reader (disabled)"));
            if (reader.enabled)
            {
                rows.Add(new KeyValuePair<string, string>("Input",
                    $"throttle {input.Throttle:0.##}, steer {input.Steer:0.##}, brake {input.Brake:0.##}, handbrake {input.Handbrake:0.##}"));
            }
        }
    }

    /// <summary>The Input tab of the hub: input components of the product, their actions and the keys bound to them.</summary>
    internal static class InputHubCards
    {
        /// <summary>
        /// Components whose Add Component menu is an Input System entry of the product ("Midgard Drive/Input System/..."
        /// or "Midgard Drive/&lt;add-on&gt;/Input System/..."), this reader first.
        /// </summary>
        public static IEnumerable<Type> InputComponentTypes() =>
            TypeCache.GetTypesWithAttribute<AddComponentMenu>()
                .Where(type => typeof(MonoBehaviour).IsAssignableFrom(type) && !type.IsAbstract)
                .Where(type => IsProductInputMenu(Menu(type)))
                .OrderBy(type => type == typeof(VehicleLocomotionInputReader) ? 0 : 1)
                .ThenBy(type => type.Name, StringComparer.Ordinal);

        private static bool IsProductInputMenu(string menu) =>
            menu != null && menu.StartsWith("Midgard Drive/", StringComparison.Ordinal) && menu.Contains("Input System/");

        private static string Menu(Type type) =>
            (type.GetCustomAttributes(typeof(AddComponentMenu), false).FirstOrDefault() as AddComponentMenu)?.componentMenu;

        public static string MenuName(Type type)
        {
            var menu = Menu(type) ?? type.Name;
            return menu.Substring(menu.LastIndexOf('/') + 1);
        }

        public static string Describe(Type type)
        {
            if (type == typeof(VehicleLocomotionInputReader)) return "Throttle, brake and reverse, steering and handbrake for the player.";
            var actions = ActionFields(type).Select(name => ObjectNames.NicifyVariableName(TrimAction(name))).ToList();
            return actions.Count > 0
                ? "Buttons: " + string.Join(", ", actions) + "."
                : "Input feedback with no actions to bind; its settings are below.";
        }

        private static string TrimAction(string name) =>
            name.EndsWith("Action", StringComparison.Ordinal) ? name.Substring(0, name.Length - "Action".Length) : name;

        private static List<string> ActionFields(Type type) =>
            type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
                .Where(field => field.FieldType == typeof(InputActionReference))
                .Select(field => field.Name)
                .ToList();

        public static void SetChassis(VehicleLocomotionInputReader reader, MidgardDriveVehicle chassis)
        {
            var serializedReader = new SerializedObject(reader);
            serializedReader.FindProperty("chassis").objectReferenceValue = chassis;
            serializedReader.ApplyModifiedProperties();
        }

        /// <summary>
        /// Points every empty action at the product's action assets, matching the action name ("hornAction" to Horn,
        /// "cruiseAction" to CruiseControl). Returns how many it set. Recorded for Undo.
        /// </summary>
        public static int AssignDefaultActions(Component component)
        {
            var available = ProductActionReferences();
            var serializedComponent = new SerializedObject(component);
            var assigned = 0;
            foreach (var field in ActionFields(component.GetType()))
            {
                var property = serializedComponent.FindProperty(field);
                if (property == null || (property.objectReferenceValue as InputActionReference)?.action != null) continue;
                var match = Match(field, available);
                if (match == null) continue;
                property.objectReferenceValue = match;
                assigned++;
            }

            serializedComponent.ApplyModifiedProperties();
            return assigned;
        }

        private static InputActionReference Match(string field, List<InputActionReference> available)
        {
            var key = Normalize(TrimAction(field));
            return available.FirstOrDefault(reference => Normalize(reference.action.name) == key)
                   ?? available.FirstOrDefault(reference => Normalize(reference.action.name).StartsWith(key, StringComparison.Ordinal));
        }

        private static string Normalize(string name) => new string(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        // The InputActionReference sub-assets of every action asset shipped with the product, the LITE default first.
        private static List<InputActionReference> ProductActionReferences()
        {
            var result = new List<InputActionReference>();
            var defaults = AssetDatabase.GUIDToAssetPath(InputSystemValidationRules.DefaultActionsGuid);
            var paths = AssetDatabase.FindAssets("t:InputActionAsset")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path == defaults || path.Contains("/LaFinca/Vehicles/"))
                .OrderBy(path => path == defaults ? 0 : 1)
                .ThenBy(path => path, StringComparer.Ordinal);
            foreach (var path in paths)
            {
                result.AddRange(AssetDatabase.LoadAllAssetsAtPath(path).OfType<InputActionReference>().Where(reference => reference.action != null));
            }

            return result;
        }

        public static VisualElement Body(Component component)
        {
            var root = new VisualElement();
            var actionFields = ActionFields(component.GetType());
            if (actionFields.Count > 0)
            {
                var row = new VisualElement();
                row.AddToClassList("md-feature-actions");
                row.Add(ActionButton("Use default actions", "Fill every empty action from the product's action assets (Undo reverts it).", () =>
                {
                    if (AssignDefaultActions(component) == 0)
                    {
                        UnityEngine.Debug.Log($"Midgard Drive: every action of {component.name} is already set or has no default.", component);
                    }
                }));
                row.Add(ActionButton("Open actions", "Open the action asset to change keys and buttons.", () =>
                {
                    var serializedComponent = new SerializedObject(component);
                    var reference = actionFields
                        .Select(field => serializedComponent.FindProperty(field)?.objectReferenceValue as InputActionReference)
                        .FirstOrDefault(item => item != null && item.asset != null);
                    if (reference != null) AssetDatabase.OpenAsset(reference.asset);
                }));
                root.Add(row);
            }

            root.Add(ComponentFieldsView.Build(component, false, (serializedObject, property) =>
                property.propertyType == SerializedPropertyType.ObjectReference && actionFields.Contains(property.name)
                    ? ActionRow(serializedObject, property)
                    : null));
            return root;
        }

        // The action field and, under it, the keys and buttons bound to it.
        private static VisualElement ActionRow(SerializedObject serializedObject, SerializedProperty property)
        {
            var row = new VisualElement();
            var field = new PropertyField(property, ObjectNames.NicifyVariableName(TrimAction(property.name)));
            field.Bind(serializedObject);
            row.Add(field);
            var keys = new VisualElement();
            keys.AddToClassList("md-binding-row");
            row.Add(keys);

            void Refresh(SerializedProperty changed)
            {
                keys.Clear();
                var spacer = new VisualElement();
                spacer.AddToClassList("md-binding-spacer");
                keys.Add(spacer);
                var action = (changed.objectReferenceValue as InputActionReference)?.action;
                if (action == null)
                {
                    keys.Add(Key("not set", "md-key--missing"));
                    return;
                }

                var shown = 0;
                foreach (var binding in action.bindings)
                {
                    if (binding.isComposite || string.IsNullOrEmpty(binding.effectivePath)) continue;
                    if (shown++ == 8) break;
                    var text = InputControlPath.ToHumanReadableString(binding.effectivePath, InputControlPath.HumanReadableStringOptions.OmitDevice);
                    if (binding.isPartOfComposite) text = ObjectNames.NicifyVariableName(binding.name) + " " + text;
                    var gamepad = binding.effectivePath.IndexOf("Gamepad", StringComparison.OrdinalIgnoreCase) >= 0
                                  || binding.effectivePath.IndexOf("XInput", StringComparison.OrdinalIgnoreCase) >= 0;
                    var key = Key(text, gamepad ? "md-key--pad" : null);
                    key.tooltip = binding.effectivePath;
                    keys.Add(key);
                }

                if (shown == 0) keys.Add(Key("no binding", "md-key--missing"));
            }

            Refresh(property);
            row.TrackPropertyValue(property, Refresh);
            return row;
        }

        private static Label Key(string text, string extraClass)
        {
            var label = new Label(text);
            label.AddToClassList("md-key");
            if (extraClass != null) label.AddToClassList(extraClass);
            return label;
        }

        private static Button ActionButton(string text, string tooltip, Action onClick)
        {
            var button = new Button(onClick) { text = text, tooltip = tooltip };
            button.AddToClassList("md-action");
            return button;
        }
    }

    [CustomEditor(typeof(VehicleLocomotionInputReader)), CanEditMultipleObjects]
    internal sealed class VehicleLocomotionInputReaderEditor : TieredComponentEditor { }
}
