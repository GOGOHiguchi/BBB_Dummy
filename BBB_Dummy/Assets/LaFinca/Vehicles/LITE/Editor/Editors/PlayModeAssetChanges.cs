using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// A Vehicle Definition or a profile changed in Play Mode is an asset, so Unity keeps the change when Play Mode stops,
    /// while component changes are lost. This records the product assets the scene's vehicles use when Play Mode starts
    /// and, when it stops, asks whether to keep or revert the ones that changed ("Keep, don't ask again" is remembered for
    /// this machine). The record lives in SessionState, so it survives the domain reload of entering Play Mode.
    /// </summary>
    [InitializeOnLoad]
    internal static class PlayModeAssetChanges
    {
        internal const string PreferenceKey = "MidgardDrive.PlayModeAssetChanges";
        private const string ListKey = "MidgardDrive.PlayModeAssets";
        private const string AssetKey = "MidgardDrive.PlayModeAsset.";

        static PlayModeAssetChanges()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        /// <summary>True when the owner chose to keep Play Mode asset changes without being asked.</summary>
        internal static bool KeepWithoutAsking
        {
            get => EditorPrefs.GetString(PreferenceKey, "ask") == "keep";
            set => EditorPrefs.SetString(PreferenceKey, value ? "keep" : "ask");
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) Record(VehicleAssets());
            else if (change == PlayModeStateChange.EnteredEditMode) Resolve();
        }

        /// <summary>The product assets the vehicles of the loaded scenes use: their definitions and the profiles they reference.</summary>
        internal static List<ScriptableObject> VehicleAssets()
        {
            var found = new List<ScriptableObject>();
            var vehicles = Object.FindObjectsByType<MidgardDriveVehicle>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(vehicle => !EditorUtility.IsPersistent(vehicle));
            foreach (var vehicle in vehicles)
            {
                foreach (var component in vehicle.GetComponentsInChildren<Component>(true).Where(IsProduct))
                {
                    Collect(component, found);
                }
            }

            // One level further: the profiles a definition or a profile names (a Drift Profile, a Drivetrain Profile).
            foreach (var asset in found.ToList()) Collect(asset, found);
            return found;
        }

        internal static void Record(IEnumerable<ScriptableObject> assets)
        {
            var keys = new List<string>();
            foreach (var asset in assets)
            {
                var key = GlobalObjectId.GetGlobalObjectIdSlow(asset).ToString();
                SessionState.SetString(AssetKey + key, EditorJsonUtility.ToJson(asset));
                keys.Add(key);
            }

            SessionState.SetString(ListKey, string.Join("\n", keys));
        }

        /// <summary>The recorded assets whose content differs now, with their recorded content.</summary>
        internal static List<(ScriptableObject asset, string recorded)> Changed()
        {
            var changed = new List<(ScriptableObject, string)>();
            foreach (var key in SessionState.GetString(ListKey, string.Empty).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var recorded = SessionState.GetString(AssetKey + key, null);
                if (recorded == null || !GlobalObjectId.TryParse(key, out var id)) continue;
                if (GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) is ScriptableObject asset && EditorJsonUtility.ToJson(asset) != recorded)
                {
                    changed.Add((asset, recorded));
                }
            }

            return changed;
        }

        internal static void Revert(IEnumerable<(ScriptableObject asset, string recorded)> changed)
        {
            foreach (var (asset, recorded) in changed)
            {
                Undo.RecordObject(asset, "Revert Play Mode changes");
                EditorJsonUtility.FromJsonOverwrite(recorded, asset);
                EditorUtility.SetDirty(asset);
            }
        }

        internal static void Clear()
        {
            foreach (var key in SessionState.GetString(ListKey, string.Empty).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                SessionState.EraseString(AssetKey + key);
            }

            SessionState.EraseString(ListKey);
        }

        private static void Resolve()
        {
            var changed = Changed();
            Clear();
            if (changed.Count == 0 || KeepWithoutAsking || Application.isBatchMode) return;
            var names = string.Join("\n", changed.Select(item => "• " + item.asset.name).Take(12));
            var choice = EditorUtility.DisplayDialogComplex("Midgard Drive: keep the Play Mode changes?",
                "These assets changed in Play Mode. Unity keeps asset changes when Play Mode stops (component changes are lost):\n\n" +
                names + "\n\nKeep them, or revert them to how they were before Play Mode?",
                "Keep", "Revert", "Keep, don't ask again");
            if (choice == 1) Revert(changed);
            else if (choice == 2) KeepWithoutAsking = true;
        }

        private static bool IsProduct(Component component) =>
            component != null && (component.GetType().Namespace ?? string.Empty).StartsWith("LaFinca.Vehicles", StringComparison.Ordinal);

        private static void Collect(Object owner, List<ScriptableObject> found)
        {
            var property = new SerializedObject(owner).GetIterator();
            while (property.Next(true))
            {
                if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                if (property.objectReferenceValue is ScriptableObject asset && EditorUtility.IsPersistent(asset)
                    && (asset.GetType().Namespace ?? string.Empty).StartsWith("LaFinca.Vehicles", StringComparison.Ordinal)
                    && !found.Contains(asset))
                {
                    found.Add(asset);
                }
            }
        }
    }
}
