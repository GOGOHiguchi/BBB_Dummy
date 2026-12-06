using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// Draws a chosen subset of census fields for one or more objects. The hub embeds it through an
    /// <see cref="InspectorElement"/>, so the fields bind to their own SerializedObject (the definition, the motor, the
    /// wheels of one axle) with multi-object editing, Undo and prefab override marks, never to the chassis'.
    /// </summary>
    internal sealed class CensusSubsetEditor : UnityEditor.Editor
    {
        private IReadOnlyList<FieldCensusEntry> _entries = Array.Empty<FieldCensusEntry>();

        public static CensusSubsetEditor Create(Object[] targets, TypeCensus census, IEnumerable<string> paths)
        {
            var editor = (CensusSubsetEditor)CreateEditor(targets, typeof(CensusSubsetEditor));
            editor._entries = paths.Select(census.Get).ToList();
            return editor;
        }

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            var ownerType = serializedObject.targetObject.GetType();
            foreach (var entry in _entries)
            {
                // The fields people tune most get a slider with the recommended band; the others stay standard fields.
                var property = serializedObject.FindProperty(entry.Path);
                if (property != null && property.propertyType == SerializedPropertyType.Float
                    && entry.Tier != FieldTier.Derived && TuningRanges.TryGet(ownerType, entry.Path, out var range))
                {
                    root.Add(new RangeField(serializedObject, entry, range));
                }
                else
                {
                    root.Add(TieredInspector.Field(serializedObject, entry));
                }
            }
            return root;
        }

        /// <summary>An InspectorElement hosting a subset editor; the editor is destroyed with the owner list.</summary>
        public static VisualElement Embed(List<UnityEditor.Editor> owned, Object[] targets, TypeCensus census, IEnumerable<string> paths)
        {
            var editor = Create(targets, census, paths);
            owned.Add(editor);
            var element = new InspectorElement(editor);
            element.style.paddingLeft = 0;
            element.style.paddingRight = 0;
            element.style.paddingTop = 0;
            element.style.paddingBottom = 0;
            return element;
        }
    }

    /// <summary>
    /// The list of validation findings: an Error/Warning/Info box per finding, with Select and, when the rule offers
    /// one, Fix. Refreshes after a Fix, when the edited object changes, and once a second for changes elsewhere.
    /// </summary>
    internal sealed class ValidationPanel : VisualElement
    {
        private readonly Func<List<ValidationIssue>> _source;
        private readonly VisualElement _list = new VisualElement();
        private readonly Label _empty;
        private string _lastSignature;

        public ValidationPanel(Func<List<ValidationIssue>> source, string emptyText = "No problems found.")
        {
            _source = source;
            AddToClassList("lafinca-validation-panel");
            _empty = new Label(emptyText);
            _empty.style.color = new Color(0.45f, 0.75f, 0.45f);
            _empty.style.marginLeft = 4;
            Add(_list);
            Add(_empty);
            Refresh();
            schedule.Execute(Refresh).Every(1000);
        }

        public IReadOnlyList<ValidationIssue> Current { get; private set; } = Array.Empty<ValidationIssue>();

        public event Action<IReadOnlyList<ValidationIssue>> Changed;

        public void Refresh()
        {
            List<ValidationIssue> issues;
            try
            {
                issues = _source() ?? new List<ValidationIssue>();
            }
            catch (Exception exception)
            {
                issues = new List<ValidationIssue>
                {
                    new ValidationIssue("INSPECTOR", ValidationSeverity.Warning, "Validation could not run: " + exception.Message, null),
                };
            }

            var signature = string.Join("\n", issues.Select(issue => issue.ToString()));
            Current = issues;
            if (signature == _lastSignature) return;
            _lastSignature = signature;

            _list.Clear();
            foreach (var issue in issues) _list.Add(BuildRow(issue));
            _empty.style.display = issues.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Changed?.Invoke(issues);
        }

        private VisualElement BuildRow(ValidationIssue issue)
        {
            var row = new VisualElement();
            row.style.marginBottom = 2;
            var box = new HelpBox($"{issue.Message}  [{issue.RuleId}]", ToMessageType(issue.Severity));
            row.Add(box);

            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.FlexEnd } };
            if (issue.Context != null)
            {
                buttons.Add(new Button(() =>
                {
                    Selection.activeObject = issue.Context;
                    EditorGUIUtility.PingObject(issue.Context);
                }) { text = "Select", tooltip = "Select the object this finding is about." });
            }

            if (issue.HasFix)
            {
                buttons.Add(new Button(() =>
                {
                    issue.ApplyFix();
                    _lastSignature = null;
                    Refresh();
                }) { text = issue.FixLabel, tooltip = "Apply the suggested correction. Undo reverts it." });
            }

            if (buttons.childCount > 0) row.Add(buttons);
            return row;
        }

        private static HelpBoxMessageType ToMessageType(ValidationSeverity severity) => severity switch
        {
            ValidationSeverity.Error => HelpBoxMessageType.Error,
            ValidationSeverity.Warning => HelpBoxMessageType.Warning,
            ValidationSeverity.Info => HelpBoxMessageType.Info,
            _ => throw new ArgumentOutOfRangeException(nameof(severity), severity, null),
        };
    }

    /// <summary>
    /// Base Inspector for the product's components and assets: validation findings first, then the tiered fields from
    /// the census. Add-ons derive one-line editors from it.
    /// </summary>
    public abstract class TieredComponentEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            BuildHeader(root);
            if (ShowValidation)
            {
                root.Add(new ValidationPanel(() => targets.Length == 1 ? VehicleValidator.ValidateObject(target) : new List<ValidationIssue>(),
                    string.Empty));
            }

            if (FieldCensus.TryGet(target.GetType(), out var census))
            {
                root.Add(TieredInspector.Build(serializedObject, census, ExcludedPaths));
            }
            else
            {
                root.Add(new HelpBox("This type has no field classification; showing every field.", HelpBoxMessageType.Info));
                InspectorElement.FillDefaultInspector(root, serializedObject, this);
            }

            BuildFooter(root);
            return root;
        }

        protected virtual bool ShowValidation => true;

        /// <summary>Census paths drawn elsewhere by this editor (excluded from the generic tiered view).</summary>
        protected virtual ISet<string> ExcludedPaths => null;

        protected virtual void BuildHeader(VisualElement root) { }

        protected virtual void BuildFooter(VisualElement root) { }
    }

    /// <summary>Generic editors of Core types without anything beyond the tiered view.</summary>
    [CustomEditor(typeof(VehicleMountPoint)), CanEditMultipleObjects]
    internal sealed class VehicleMountPointEditor : TieredComponentEditor { }

    [CustomEditor(typeof(VehicleSurfaceAuthoring)), CanEditMultipleObjects]
    internal sealed class VehicleSurfaceAuthoringEditor : TieredComponentEditor { }

    [CustomEditor(typeof(SlopeThresholdDefinition)), CanEditMultipleObjects]
    internal sealed class SlopeThresholdDefinitionEditor : TieredComponentEditor { }
}
