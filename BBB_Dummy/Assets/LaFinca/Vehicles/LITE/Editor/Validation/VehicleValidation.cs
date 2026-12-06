using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LaFinca.Vehicles.Editor
{
    public enum ValidationSeverity
    {
        Info = 0,
        Warning = 1,
        Error = 2,
    }

    /// <summary>
    /// One validation finding: what is wrong, why it matters, and, when the correction is safe, a Fix. Rules only
    /// detect and explain; the Fix runs only when the user presses its button (or a test calls it), through
    /// SerializedObject or Undo so it can be undone.
    /// </summary>
    public sealed class ValidationIssue
    {
        public ValidationIssue(string ruleId, ValidationSeverity severity, string message, Object context,
            string fixLabel = null, Action fix = null)
        {
            RuleId = ruleId ?? throw new ArgumentNullException(nameof(ruleId));
            Severity = severity;
            Message = message ?? string.Empty;
            Context = context;
            FixLabel = fix != null ? (string.IsNullOrEmpty(fixLabel) ? "Fix" : fixLabel) : null;
            _fix = fix;
        }

        private readonly Action _fix;

        /// <summary>Stable rule identifier (e.g. <c>VEH005</c>), also the anchor of the rule's documentation page.</summary>
        public string RuleId { get; }
        public ValidationSeverity Severity { get; }
        public string Message { get; }

        /// <summary>The object the finding is about (selected by the Inspector's "Select" button).</summary>
        public Object Context { get; }

        public bool HasFix => _fix != null;
        public string FixLabel { get; }

        public void ApplyFix()
        {
            if (_fix == null) throw new InvalidOperationException($"{RuleId} has no Fix.");
            _fix();
        }

        public override string ToString() => $"{Severity} {RuleId}: {Message}";
    }

    /// <summary>
    /// Contributes validation rules. Each product Editor assembly declares one (the Core, the Input System integration,
    /// the Combat Kit); they are found with <see cref="TypeCache"/>.
    /// </summary>
    public abstract class VehicleValidationProvider
    {
        /// <summary>Rules about the vehicle as a whole: components on the root, wheels, axles.</summary>
        public virtual void ValidateVehicle(MidgardDriveVehicle chassis, List<ValidationIssue> issues) { }

        /// <summary>Rules about one object on its own (a component or an asset), shown in that object's Inspector.</summary>
        public virtual void ValidateObject(Object target, List<ValidationIssue> issues) { }
    }

    /// <summary>Runs every <see cref="VehicleValidationProvider"/>. Pure detection: nothing is changed.</summary>
    public static class VehicleValidator
    {
        private static List<VehicleValidationProvider> _providers;

        internal static IReadOnlyList<VehicleValidationProvider> Providers
        {
            get
            {
                if (_providers == null)
                {
                    _providers = TypeCache.GetTypesDerivedFrom<VehicleValidationProvider>()
                        .Where(type => !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) != null)   // test doubles with arguments are skipped
                        .OrderBy(type => type.FullName, StringComparer.Ordinal)
                        .Select(type => (VehicleValidationProvider)Activator.CreateInstance(type))
                        .ToList();
                }

                return _providers;
            }
        }

        /// <summary>
        /// Every finding for the vehicle: the vehicle rules, plus the object rules of each component on the root and on the
        /// wheels, of the Vehicle Definition and of its Drift Profile. Sorted Error, Warning, Info.
        /// </summary>
        public static List<ValidationIssue> ValidateVehicle(MidgardDriveVehicle chassis)
        {
            var issues = new List<ValidationIssue>();
            if (chassis == null) return issues;

            foreach (var provider in Providers) provider.ValidateVehicle(chassis, issues);

            foreach (var target in VehicleObjects(chassis))
            {
                foreach (var provider in Providers) provider.ValidateObject(target, issues);
            }

            return Sort(issues);
        }

        /// <summary>The object rules for one component or asset.</summary>
        public static List<ValidationIssue> ValidateObject(Object target)
        {
            var issues = new List<ValidationIssue>();
            if (target == null) return issues;
            foreach (var provider in Providers) provider.ValidateObject(target, issues);
            return Sort(issues);
        }

        internal static IEnumerable<Object> VehicleObjects(MidgardDriveVehicle chassis)
        {
            var seen = new HashSet<Object>();
            foreach (var component in chassis.GetComponents<MonoBehaviour>())
            {
                if (component != null && component != chassis && seen.Add(component)) yield return component;
            }

            foreach (var wheel in chassis.GetComponentsInChildren<VehicleWheelBinding>(true))
            {
                if (seen.Add(wheel)) yield return wheel;
            }

            var definition = chassis.Definition;
            if (definition != null && seen.Add(definition))
            {
                yield return definition;
                if (definition.DriftProfile != null && seen.Add(definition.DriftProfile)) yield return definition.DriftProfile;
            }
        }

        private static List<ValidationIssue> Sort(List<ValidationIssue> issues) =>
            issues.Select((issue, index) => (issue, index))
                .OrderByDescending(pair => pair.issue.Severity)
                .ThenBy(pair => pair.index)
                .Select(pair => pair.issue)
                .ToList();

        /// <summary>Counts per severity, for the hub's setup status line.</summary>
        public static (int errors, int warnings, int infos) Count(IEnumerable<ValidationIssue> issues)
        {
            int errors = 0, warnings = 0, infos = 0;
            foreach (var issue in issues)
            {
                switch (issue.Severity)
                {
                    case ValidationSeverity.Error: errors++; break;
                    case ValidationSeverity.Warning: warnings++; break;
                    case ValidationSeverity.Info: infos++; break;
                }
            }

            return (errors, warnings, infos);
        }
    }

    /// <summary>Small helpers shared by the Fix actions: every write goes through SerializedObject (Undo-recorded).</summary>
    public static class ValidationFixes
    {
        public static void SetFloat(Object target, string path, float value, string undoName)
        {
            var serializedObject = new SerializedObject(target);
            var property = serializedObject.FindProperty(path)
                           ?? throw new ArgumentException($"{target.GetType().Name} has no serialized '{path}'.");
            property.floatValue = value;
            serializedObject.ApplyModifiedProperties();   // records the Undo step
            Undo.SetCurrentGroupName(undoName);
        }

        public static void SetBool(Object target, string path, bool value, string undoName)
        {
            var serializedObject = new SerializedObject(target);
            var property = serializedObject.FindProperty(path)
                           ?? throw new ArgumentException($"{target.GetType().Name} has no serialized '{path}'.");
            property.boolValue = value;
            serializedObject.ApplyModifiedProperties();   // records the Undo step
            Undo.SetCurrentGroupName(undoName);
        }

        public static void SetEnum(Object target, string path, int value, string undoName)
        {
            var serializedObject = new SerializedObject(target);
            var property = serializedObject.FindProperty(path)
                           ?? throw new ArgumentException($"{target.GetType().Name} has no serialized '{path}'.");
            property.intValue = value;
            serializedObject.ApplyModifiedProperties();   // records the Undo step
            Undo.SetCurrentGroupName(undoName);
        }

        public static void SetObject(Object target, string path, Object value, string undoName)
        {
            var serializedObject = new SerializedObject(target);
            var property = serializedObject.FindProperty(path)
                           ?? throw new ArgumentException($"{target.GetType().Name} has no serialized '{path}'.");
            property.objectReferenceValue = value;
            serializedObject.ApplyModifiedProperties();   // records the Undo step
            Undo.SetCurrentGroupName(undoName);
        }

        public static void SetString(Object target, string path, string value, string undoName)
        {
            var serializedObject = new SerializedObject(target);
            var property = serializedObject.FindProperty(path)
                           ?? throw new ArgumentException($"{target.GetType().Name} has no serialized '{path}'.");
            property.stringValue = value;
            serializedObject.ApplyModifiedProperties();   // records the Undo step
            Undo.SetCurrentGroupName(undoName);
        }

        public static T AddComponent<T>(GameObject gameObject) where T : Component => Undo.AddComponent<T>(gameObject);
    }
}
