using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// One feature an add-on shows in the Midgard Drive Vehicle hub: a card in a tab that turns a runtime component on or off
    /// and edits its fields in place. The hub only references the component; the add-on keeps its own runtime type.
    /// Add-ons return these from <see cref="VehicleModuleDescriptor.GetHubFeatures"/>.
    /// </summary>
    public sealed class VehicleHubFeature
    {
        public VehicleHubFeature(string tab, string title, string description, Type componentType, int order = 0)
        {
            Tab = tab;
            Title = title;
            Description = description;
            ComponentType = componentType;
            Order = order;
        }

        /// <summary>Hub tab of the card. A tab the hub does not have yet (for example "Input" or "Feel") is added.</summary>
        public string Tab { get; }
        public string Title { get; }
        public string Description { get; }

        /// <summary>The runtime component the card turns on and off; null for a panel-only card (see <see cref="BuildPanel"/>).</summary>
        public Type ComponentType { get; }

        /// <summary>Order inside the tab, lowest first.</summary>
        public int Order { get; }

        /// <summary>Where the component lives. Default: the vehicle root.</summary>
        public Func<MidgardDriveVehicle, GameObject> Host { get; set; } = chassis => chassis.gameObject;

        /// <summary>Runs after "Add" put the component on the vehicle, inside the same Undo step (assign defaults here).</summary>
        public Action<MidgardDriveVehicle, Component> OnAdded { get; set; }

        /// <summary>Replaces the generic field view of the component (for example the action list of an input reader).</summary>
        public Func<MidgardDriveVehicle, Component, VisualElement> BuildBody { get; set; }

        /// <summary>For a panel-only card: the whole body. The card then has no On/Off.</summary>
        public Func<MidgardDriveVehicle, VisualElement> BuildPanel { get; set; }

        /// <summary>Text shown when "Add" is not possible on this vehicle (null = possible).</summary>
        public Func<MidgardDriveVehicle, string> Unavailable { get; set; }
    }

    /// <summary>
    /// The components on the vehicle root that the hub edits (the motor and every add-on card's component there), and
    /// their visibility in the Inspector. Hiding sets <see cref="HideFlags.HideInInspector"/>, saved with the vehicle; the
    /// components keep working. Unity's Undo does not restore hide flags, so "Show components" is the way back.
    /// </summary>
    internal static class HubManagedComponents
    {
        public static List<Component> On(MidgardDriveVehicle chassis, IEnumerable<VehicleHubFeature> features)
        {
            var result = new List<Component>();
            var motor = chassis.GetComponent<WheelColliderVehicleMotor>();
            if (motor != null) result.Add(motor);
            foreach (var feature in features)
            {
                if (feature.ComponentType == null) continue;
                GameObject host;
                try
                {
                    host = feature.Host(chassis);
                }
                catch (Exception)
                {
                    continue;
                }

                if (host != chassis.gameObject) continue;
                var component = host.GetComponent(feature.ComponentType);
                if (component != null && !result.Contains(component)) result.Add(component);
            }

            return result;
        }

        public static bool AnyHidden(IEnumerable<Component> components) => components.Any(IsHidden);

        public static bool IsHidden(Component component) => component != null && (component.hideFlags & HideFlags.HideInInspector) != 0;

        public static void SetHidden(IReadOnlyCollection<Component> components, bool hidden)
        {
            if (components.Count == 0) return;
            Undo.SetCurrentGroupName(hidden ? "Hide vehicle components" : "Show vehicle components");
            foreach (var component in components)
            {
                // Through the serialized m_ObjectHideFlags, so the change is saved and a prefab instance records it as an
                // override like any field.
                var serializedComponent = new SerializedObject(component);
                var flags = serializedComponent.FindProperty("m_ObjectHideFlags");
                if (flags == null)
                {
                    Undo.RecordObject(component, hidden ? "Hide vehicle components" : "Show vehicle components");
                    component.hideFlags = hidden ? component.hideFlags | HideFlags.HideInInspector : component.hideFlags & ~HideFlags.HideInInspector;
                    EditorUtility.SetDirty(component);
                    continue;
                }

                var value = (HideFlags)flags.intValue;
                flags.intValue = (int)(hidden ? value | HideFlags.HideInInspector : value & ~HideFlags.HideInInspector);
                serializedComponent.ApplyModifiedProperties();
            }

            ActiveEditorTracker.sharedTracker.ForceRebuild();
        }
    }

    /// <summary>Builds the hub card of a <see cref="VehicleHubFeature"/>.</summary>
    internal static class VehicleHubFeatureCard
    {
        public static VisualElement Build(VehicleHubFeature feature, MidgardDriveVehicle chassis, Action rebuild)
        {
            var key = "lafinca-hub-feature-" + feature.Tab + "-" + feature.Title;
            if (feature.ComponentType == null)
            {
                var panelCard = InspectorStyle.CollapsibleCard(feature.Title, feature.Description, key, false, out var panelBody);
                var panel = feature.BuildPanel?.Invoke(chassis);
                if (panel != null) panelBody.Add(panel);
                return panelCard;
            }

            var host = feature.Host(chassis);
            var component = host != null ? host.GetComponent(feature.ComponentType) : null;
            // In the Editor a missing component comes back as a "fake null" object: Unity's == says null, a type test does not.
            if (component == null) component = null;
            var card = InspectorStyle.CollapsibleCard(feature.Title, feature.Description, key, false, out var body);
            card.AddToClassList("md-feature");
            var header = card.Q(className: "md-card-header");
            var disabled = component is Behaviour behaviour && !behaviour.enabled;
            var chip = InspectorStyle.Text(component == null ? "Off" : disabled ? "On · disabled" : "On", "md-chip");
            chip.AddToClassList(component == null ? "md-chip--off" : disabled ? "md-chip--none" : "md-chip--on");
            if (disabled) chip.tooltip = "The component is on the vehicle but its checkbox is off (a script may switch it on at Play).";
            // The chip sits before the chevron.
            header.Insert(header.childCount - 1, chip);
            if (component == null) card.AddToClassList("md-feature--off");

            var actions = new VisualElement();
            actions.AddToClassList("md-feature-actions");
            body.Add(actions);
            if (component == null)
            {
                var reason = host == null ? "Nothing to put it on in this vehicle." : feature.Unavailable?.Invoke(chassis);
                if (reason != null)
                {
                    actions.Add(InspectorStyle.Text(reason, "md-module-summary"));
                }
                else
                {
                    actions.Add(InspectorStyle.Action("Add to vehicle", $"Add {ObjectNames.NicifyVariableName(feature.ComponentType.Name)} (Undo reverts it).", () =>
                    {
                        Undo.SetCurrentGroupName("Add " + feature.Title);
                        var group = Undo.GetCurrentGroup();
                        var added = Undo.AddComponent(host, feature.ComponentType);
                        if (added != null) feature.OnAdded?.Invoke(chassis, added);
                        Undo.CollapseUndoOperations(group);
                        SessionState.SetBool(key, true);
                        rebuild();
                    }, primary: true));
                }

                return card;
            }

            actions.Add(InspectorStyle.Action("Select", "Select the component.", () =>
            {
                Selection.activeObject = component;
                EditorGUIUtility.PingObject(component);
            }));
            var remove = InspectorStyle.Action("Remove", $"Remove {ObjectNames.NicifyVariableName(feature.ComponentType.Name)} (Undo reverts it).", () =>
            {
                Undo.DestroyObjectImmediate(component);
                rebuild();
            });
            var requiredBy = VehicleModuleDescriptor.RequiredBy(component, Array.Empty<Component>());
            if (requiredBy != null)
            {
                remove.SetEnabled(false);
                remove.tooltip = $"{ObjectNames.NicifyVariableName(requiredBy.GetType().Name)} needs it; remove that first.";
            }

            actions.Add(remove);
            body.Add(feature.BuildBody != null ? feature.BuildBody(chassis, component) : ComponentFieldsView.Build(component));
            return card;
        }
    }

    /// <summary>
    /// Inspector of a component the hub edits (an add-on card): a line saying where it is edited with "Open in hub", and
    /// every field under "All fields" for debugging. Add-ons derive one-line editors from it.
    /// </summary>
    public abstract class HubManagedComponentEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            InspectorStyle.Apply(root);
            var component = (Component)target;
            var chassis = FindChassis(component);
            var feature = chassis != null ? FindFeature(chassis, component.GetType()) : null;

            var banner = new VisualElement();
            banner.AddToClassList("md-managed");
            var text = feature != null
                ? $"Edited in Midgard Drive  ›  {feature.Tab}  ›  {feature.Title}"
                : "Part of Midgard Drive. The vehicle's Midgard Drive Inspector turns it on and off.";
            banner.Add(InspectorStyle.Text(text, "md-managed-text"));
            if (chassis != null)
            {
                banner.Add(InspectorStyle.Action("Open in hub", "Select the vehicle and open this card in Midgard Drive.", () =>
                {
                    if (feature != null)
                    {
                        SessionState.SetString("lafinca-hub-tab", feature.Tab);
                        SessionState.SetBool("lafinca-hub-feature-" + feature.Tab + "-" + feature.Title, true);
                    }

                    OpenHub(chassis, component);
                }, primary: true));
            }

            root.Add(banner);
            var all = new Foldout { text = "All fields", value = false, viewDataKey = "lafinca-managed-all-" + target.GetType().Name };
            all.AddToClassList("md-inline-foldout");
            all.Add(ComponentFieldsView.Build(target));
            root.Add(all);
            return root;
        }

        /// <summary>Selects the vehicle, folds <paramref name="from"/> when it sits on the same object, and unfolds the hub.</summary>
        public static void OpenHub(MidgardDriveVehicle chassis, Component from)
        {
            if (from != null && from.gameObject == chassis.gameObject) UnityEditorInternal.InternalEditorUtility.SetIsInspectorExpanded(from, false);
            UnityEditorInternal.InternalEditorUtility.SetIsInspectorExpanded(chassis, true);
            Selection.activeObject = chassis.gameObject;
            ActiveEditorTracker.sharedTracker.ForceRebuild();
        }

        // The vehicle above the component, else the one a "MidgardDriveVehicle" field names (a camera rig's target).
        private static MidgardDriveVehicle FindChassis(Component component)
        {
            var chassis = component.GetComponentInParent<MidgardDriveVehicle>();
            if (chassis != null) return chassis;
            var property = new SerializedObject(component).GetIterator();
            while (property.NextVisible(true))
            {
                if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue is MidgardDriveVehicle named) return named;
            }

            return null;
        }

        private static VehicleHubFeature FindFeature(MidgardDriveVehicle chassis, Type type)
        {
            foreach (var descriptor in VehicleModuleCatalog.Installed.Values)
            {
                IEnumerable<VehicleHubFeature> features;
                try
                {
                    features = descriptor.GetHubFeatures(chassis);
                }
                catch (Exception)
                {
                    continue;
                }

                var match = features?.FirstOrDefault(feature => feature.ComponentType == type);
                if (match != null) return match;
            }

            return null;
        }
    }

    /// <summary>
    /// The fields of any product component or asset, drawn from its own attributes: each [Header] starts a group, a float
    /// with [Range] gets the slider (with the recommended band when <see cref="TuningRanges"/> knows the field), the
    /// [Tooltip] becomes the tooltip. A profile asset referenced by the object can be edited inline, with its sharing.
    /// </summary>
    public static class ComponentFieldsView
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        public static VisualElement Build(Object target, bool inlineProfiles = true) => Build(target, inlineProfiles, null);

        /// <summary>
        /// As above; <paramref name="custom"/> may return the element for a property (for example an input action with
        /// its keys), or null for the standard one.
        /// </summary>
        public static VisualElement Build(Object target, bool inlineProfiles, Func<SerializedObject, SerializedProperty, VisualElement> custom)
        {
            var root = new VisualElement();
            root.AddToClassList("md-fields");
            var serializedObject = new SerializedObject(target);
            var type = target.GetType();
            var property = serializedObject.GetIterator();
            var enter = true;
            while (property.NextVisible(enter))
            {
                enter = false;
                if (property.propertyPath == "m_Script") continue;
                var field = FindField(type, property.name);
                var header = field?.GetCustomAttribute<HeaderAttribute>();
                if (header != null) root.Add(InspectorStyle.Text(header.header, "md-subhead"));

                var label = ObjectNames.NicifyVariableName(property.name);
                var tooltip = field?.GetCustomAttribute<TooltipAttribute>()?.tooltip ?? string.Empty;
                var range = field?.GetCustomAttribute<RangeAttribute>();
                var customElement = custom?.Invoke(serializedObject, property.Copy());
                if (customElement != null)
                {
                    customElement.tooltip = string.IsNullOrEmpty(customElement.tooltip) ? tooltip : customElement.tooltip;
                    root.Add(customElement);
                }
                else if (property.propertyType == SerializedPropertyType.Float && TuningRanges.TryGet(type, property.propertyPath, out var tuning))
                {
                    root.Add(new RangeField(serializedObject, property.propertyPath, label, tooltip, tuning, true));
                }
                else if (property.propertyType == SerializedPropertyType.Float && range != null)
                {
                    root.Add(new RangeField(serializedObject, property.propertyPath, label, tooltip,
                        new TuningRange(range.min, range.max, range.min, range.max, string.Empty), false));
                }
                else
                {
                    var propertyField = new PropertyField(property.Copy(), label) { tooltip = tooltip };
                    propertyField.Bind(serializedObject);
                    root.Add(propertyField);
                    if (inlineProfiles && property.propertyType == SerializedPropertyType.ObjectReference && IsProductAsset(field?.FieldType))
                    {
                        root.Add(InlineProfile(serializedObject, property.propertyPath));
                    }
                }
            }

            return root;
        }

        // A ScriptableObject of the product (a profile, a setup): edited in place under its object field.
        private static bool IsProductAsset(Type type) =>
            type != null && typeof(ScriptableObject).IsAssignableFrom(type) && (type.Namespace ?? string.Empty).StartsWith("LaFinca.Vehicles", StringComparison.Ordinal);

        private static VisualElement InlineProfile(SerializedObject owner, string path)
        {
            var holder = new VisualElement();
            holder.AddToClassList("md-inline-profile");
            Object shown = null;

            void Refresh()
            {
                owner.Update();
                var asset = owner.FindProperty(path)?.objectReferenceValue;
                if (asset == shown && holder.childCount > 0) return;
                shown = asset;
                holder.Clear();
                if (asset == null) return;
                var foldout = new Foldout { text = "Edit " + asset.name, value = false };
                foldout.AddToClassList("md-inline-foldout");
                var users = SharedAssetUsage.CountProjectUsers(asset);
                if (users > 1)
                {
                    foldout.Add(InspectorStyle.Text(SharedAssetUsage.DescribeSharing(asset, users), "md-module-summary"));
                }

                foldout.Add(Build(asset, false, null));
                holder.Add(foldout);
            }

            Refresh();
            holder.TrackSerializedObjectValue(owner, _ => Refresh());
            return holder;
        }

        private static FieldInfo FindField(Type type, string name)
        {
            for (var current = type; current != null && current != typeof(MonoBehaviour) && current != typeof(ScriptableObject); current = current.BaseType)
            {
                var field = current.GetField(name, Fields);
                if (field != null) return field;
            }

            return null;
        }
    }
}
