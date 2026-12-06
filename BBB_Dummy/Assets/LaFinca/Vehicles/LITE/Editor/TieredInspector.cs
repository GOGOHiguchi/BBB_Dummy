using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// Builds a UI Toolkit Inspector from a <see cref="TypeCensus"/>: every field is a <see cref="PropertyField"/>
    /// bound to its <see cref="SerializedProperty"/>, so multi-object editing, Undo and prefab override marks come from
    /// Unity. Beginner and Normal fields are grouped by section; Advanced, Derived (read-only), Debug and Deprecated
    /// fields sit in collapsed groups; Internal fields are never drawn.
    /// </summary>
    public static class TieredInspector
    {
        public const string AdvancedGroupLabel = "Advanced";
        public const string DebugGroupLabel = "Debug";
        public const string DeprecatedGroupLabel = "Deprecated";
        public const string DerivedGroupLabel = "Derived (read-only)";

        /// <summary>Builds the full tiered view of <paramref name="serializedObject"/>.</summary>
        public static VisualElement Build(SerializedObject serializedObject, TypeCensus census, ISet<string> excludedPaths = null)
        {
            var root = new VisualElement();
            root.AddToClassList("lafinca-tiered-inspector");

            var entries = census.Entries
                .Where(entry => !entry.IsNeverShown && (excludedPaths == null || !excludedPaths.Contains(entry.Path)))
                .ToList();

            foreach (var section in census.Sections)
            {
                var sectionEntries = entries.Where(entry => entry.Section == section && entry.IsInDefaultView).ToList();
                if (sectionEntries.Count == 0) continue;
                root.Add(SectionHeader(section));
                foreach (var entry in sectionEntries) root.Add(Field(serializedObject, entry));
            }

            AddGroup(root, AdvancedGroupLabel, serializedObject, entries.Where(entry => entry.Tier == FieldTier.Advanced), true);
            AddGroup(root, DerivedGroupLabel, serializedObject, entries.Where(entry => entry.Tier == FieldTier.Derived), true,
                readOnly: true);
            AddGroup(root, DebugGroupLabel, serializedObject, entries.Where(entry => entry.Tier == FieldTier.Debug), false);

            var deprecated = entries.Where(entry => entry.Tier == FieldTier.Deprecated).ToList();
            if (deprecated.Count > 0)
            {
                var foldout = Foldout(DeprecatedGroupLabel, false);
                foldout.Add(new HelpBox(
                    "These fields are kept so existing assets load unchanged. New setups should not rely on them.",
                    HelpBoxMessageType.Warning));
                foreach (var entry in deprecated) foldout.Add(Field(serializedObject, entry));
                root.Add(foldout);
            }

            AddUnclassified(root, serializedObject, census);
            return root;
        }

        /// <summary>The entries shown without expanding any group (Beginner and Normal whose condition holds).</summary>
        public static IEnumerable<FieldCensusEntry> DefaultViewEntries(TypeCensus census, SerializedObject serializedObject) =>
            census.Entries.Where(entry => entry.IsInDefaultView
                                          && (entry.VisibleWhen == null || serializedObject == null || entry.VisibleWhen(serializedObject)));

        /// <summary>A bound field with the census label and tooltip; hidden while its condition is false.</summary>
        public static PropertyField Field(SerializedObject serializedObject, FieldCensusEntry entry, bool readOnly = false)
        {
            var property = serializedObject.FindProperty(entry.Path);
            var field = new PropertyField(property, entry.Label) { tooltip = entry.Tooltip };
            field.name = entry.Path;
            // Bound by the InspectorElement that hosts the editor; fields of another object go through a
            // CensusSubsetEditor (its own InspectorElement), never a manual Bind here.
            if (readOnly || entry.Tier == FieldTier.Derived) field.SetEnabled(false);
            ShowOnlyCensusText(field, entry.Tooltip);

            if (entry.VisibleWhen != null)
            {
                void Refresh() => field.style.display = entry.VisibleWhen(serializedObject) ? DisplayStyle.Flex : DisplayStyle.None;
                Refresh();
                field.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            }

            return field;
        }

        /// <summary>
        /// A PropertyField also draws the field's source attributes ([Header] decorators and the [Tooltip] on its
        /// label). PropertyField builds its children when it binds, so this runs after each layout.
        /// </summary>
        internal const string DecoratorContainerClass = "unity-decorator-drawers-container";

        internal static void ShowOnlyCensusText(PropertyField field, string tooltip)
        {
            void Clean(GeometryChangedEvent _)
            {
                field.Query(className: DecoratorContainerClass).ForEach(element => element.style.display = DisplayStyle.None);
                field.Query<VisualElement>().ForEach(element =>
                {
                    if (!string.IsNullOrEmpty(element.tooltip) && element.tooltip != tooltip) element.tooltip = tooltip;
                });
            }

            field.RegisterCallback<GeometryChangedEvent>(Clean);
        }

        public static PropertyField Field(SerializedObject serializedObject, TypeCensus census, string path, bool readOnly = false) =>
            Field(serializedObject, census.Get(path), readOnly);

        public static Label SectionHeader(string text)
        {
            var label = new Label(text);
            label.AddToClassList("lafinca-section-header");
            label.style.unityFontStyleAndWeight = UnityEngine.FontStyle.Bold;
            label.style.marginTop = 6;
            label.style.marginBottom = 2;
            return label;
        }

        public static Foldout Foldout(string text, bool expanded)
        {
            var foldout = new Foldout { text = text, value = expanded };
            foldout.style.marginTop = 4;
            return foldout;
        }

        private static void AddGroup(VisualElement root, string label, SerializedObject serializedObject,
            IEnumerable<FieldCensusEntry> groupEntries, bool groupBySection, bool readOnly = false)
        {
            var list = groupEntries.ToList();
            if (list.Count == 0) return;
            var foldout = Foldout(label, false);
            string currentSection = null;
            foreach (var entry in list)
            {
                if (groupBySection && entry.Section != currentSection)
                {
                    currentSection = entry.Section;
                    foldout.Add(SectionHeader(currentSection));
                }

                foldout.Add(Field(serializedObject, entry, readOnly));
            }

            root.Add(foldout);
        }

        // A serialized field without a census entry is still drawn (nothing silently disappears) and flagged, and the
        // census tests fail for it.
        private static void AddUnclassified(VisualElement root, SerializedObject serializedObject, TypeCensus census)
        {
            var unclassified = FieldCensus.EnumerateSerializedPaths(serializedObject, census)
                .Where(path => !census.TryGet(path, out _))
                .ToList();
            if (unclassified.Count == 0) return;

            var foldout = Foldout("Unclassified", false);
            foldout.Add(new HelpBox("These fields have no Inspector classification yet.", HelpBoxMessageType.Info));
            foreach (var path in unclassified)
            {
                foldout.Add(new PropertyField(serializedObject.FindProperty(path)));
            }

            root.Add(foldout);
        }
    }
}
