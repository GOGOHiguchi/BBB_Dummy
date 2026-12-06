using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// Who uses a shared asset: the prefabs and scenes that reference it directly, plus loaded scene objects that
    /// reference it through a Midgard Drive Vehicle. Editing the asset changes all of them, so the Inspector shows the count
    /// next to the fields and offers "Duplicate for this vehicle".
    /// </summary>
    internal static class SharedAssetUsage
    {
        private static readonly Dictionary<string, int> Cache = new Dictionary<string, int>(StringComparer.Ordinal);
        private static bool _hooked;

        /// <summary>
        /// Pure part: how many of <paramref name="candidatePaths"/> list <paramref name="assetPath"/> among their
        /// dependencies (the asset itself is not counted).
        /// </summary>
        public static int CountReferencingAssets(string assetPath, IEnumerable<string> candidatePaths,
            Func<string, IEnumerable<string>> dependencies)
        {
            if (string.IsNullOrEmpty(assetPath)) return 0;
            var count = 0;
            foreach (var candidate in candidatePaths)
            {
                if (string.Equals(candidate, assetPath, StringComparison.Ordinal)) continue;
                if (dependencies(candidate).Any(path => string.Equals(path, assetPath, StringComparison.Ordinal))) count++;
            }

            return count;
        }

        /// <summary>
        /// Prefabs and scenes under Assets that use <paramref name="asset"/>, directly or through a base prefab or a nested
        /// prefab (recursive dependencies, so every prefab variant that inherits it counts). Cached until the project changes.
        /// </summary>
        public static int CountProjectUsers(Object asset)
        {
            var path = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(path)) return 0;
            Hook();
            if (Cache.TryGetValue(path, out var cached)) return cached;

            var candidates = AssetDatabase.FindAssets("t:Prefab t:Scene", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Distinct(StringComparer.Ordinal);
            var count = CountReferencingAssets(path, candidates, candidate => AssetDatabase.GetDependencies(candidate, true));
            Cache[path] = count;
            return count;
        }

        /// <summary>Midgard Drive Vehicle objects in the loaded scenes (and prefab stage) that use <paramref name="definition"/>.</summary>
        public static int CountLoadedChassisUsers(VehicleDefinition definition)
        {
            if (definition == null) return 0;
            return Resources.FindObjectsOfTypeAll<MidgardDriveVehicle>()
                .Count(chassis => chassis != null && chassis.Definition == definition && !EditorUtility.IsPersistent(chassis));
        }

        /// <summary>The number shown by the Inspector: project prefabs and scenes, or loaded objects if that is larger.</summary>
        public static int CountUsers(VehicleDefinition definition) =>
            definition == null ? 0 : Math.Max(CountProjectUsers(definition), CountLoadedChassisUsers(definition));

        /// <summary>Text for the shared-asset notice, or null when only one object (or none) uses the asset.</summary>
        public static string DescribeSharing(Object asset, int users) =>
            users <= 1
                ? null
                : $"'{asset.name}' is shared by {users} prefabs or scenes. Changes here apply to all of them.";

        /// <summary>
        /// Copies <paramref name="definition"/> next to the original as "&lt;name&gt;_&lt;vehicle&gt;.asset" and assigns the copy to
        /// <paramref name="chassis"/> through its SerializedObject (Undo-recorded). Returns the copy.
        /// </summary>
        public static VehicleDefinition DuplicateForVehicle(MidgardDriveVehicle chassis)
        {
            if (chassis == null) throw new ArgumentNullException(nameof(chassis));
            var source = chassis.Definition;
            if (source == null) throw new InvalidOperationException("The chassis has no Vehicle Definition to duplicate.");

            var sourcePath = AssetDatabase.GetAssetPath(source);
            var folder = string.IsNullOrEmpty(sourcePath) ? "Assets" : Path.GetDirectoryName(sourcePath)?.Replace('\\', '/');
            var targetPath = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{source.name}_{Sanitize(chassis.gameObject.name)}.asset");

            VehicleDefinition copy;
            if (!string.IsNullOrEmpty(sourcePath) && AssetDatabase.CopyAsset(sourcePath, targetPath))
            {
                copy = AssetDatabase.LoadAssetAtPath<VehicleDefinition>(targetPath);
            }
            else
            {
                copy = Object.Instantiate(source);
                AssetDatabase.CreateAsset(copy, targetPath);
            }

            ValidationFixes.SetObject(chassis, "definition", copy, "Duplicate Vehicle Definition");
            Invalidate();
            return copy;
        }

        public static void Invalidate() => Cache.Clear();

        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            EditorApplication.projectChanged += Invalidate;
        }

        private static string Sanitize(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return new string((name ?? "Vehicle").Select(c => invalid.Contains(c) || c == ' ' ? '_' : c).ToArray());
        }
    }
}
