using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>State of an add-on module for one vehicle. The license is never checked.</summary>
    public enum VehicleModuleState
    {
        /// <summary>The module's package is not in the project.</summary>
        NotInstalled = 0,
        /// <summary>The package is in the project but this vehicle does not use it.</summary>
        InstalledDisabled = 1,
        /// <summary>This vehicle has the module's component(s).</summary>
        Enabled = 2,
    }

    /// <summary>
    /// Describes an add-on module to the Midgard Drive Vehicle hub. The add-on's Editor assembly declares one subclass; the
    /// Core finds it with <see cref="TypeCache"/>, so "installed" means "its Editor assembly compiled". No network
    /// call, no license check, no runtime reflection; works the same with UPM and.unitypackage installs.
    /// </summary>
    public abstract class VehicleModuleDescriptor
    {
        /// <summary>Stable id, matching an entry of <see cref="VehicleModuleCatalog.Known"/>.</summary>
        public abstract string Id { get; }

        /// <summary>
        /// False for modules set up elsewhere than on the vehicle (the Terrain integration lives on Terrains): the panel
        /// then shows them as installed, with no Add or Configure button.
        /// </summary>
        public virtual bool AppliesToVehicle => true;

        /// <summary>True when the vehicle has the module's component(s).</summary>
        public abstract bool IsEnabledOn(MidgardDriveVehicle chassis);

        /// <summary>Adds the module's main component(s) to the vehicle, with Undo. Returns the object to select.</summary>
        public abstract UnityEngine.Object Enable(MidgardDriveVehicle chassis);

        /// <summary>The object whose Inspector configures the module on this vehicle (selected by "Configure").</summary>
        public abstract UnityEngine.Object GetConfigurationTarget(MidgardDriveVehicle chassis);

        /// <summary>
        /// The components "Remove from vehicle" takes off, dependents first. The default is the configuration target when
        /// it is a component of this vehicle; modules that add several components override it.
        /// </summary>
        public virtual IEnumerable<Component> GetVehicleComponents(MidgardDriveVehicle chassis)
        {
            if (chassis != null && GetConfigurationTarget(chassis) is Component component && component.transform.IsChildOf(chassis.transform))
            {
                yield return component;
            }
        }

        /// <summary>
        /// Removes the module's components from the vehicle in one Undo step. A component another component still
        /// requires stays, with a warning. Settings kept on assets (profiles, maps) are not touched.
        /// </summary>
        public virtual void Disable(MidgardDriveVehicle chassis)
        {
            if (chassis == null) return;
            var components = GetVehicleComponents(chassis).Where(component => component != null).Distinct().ToList();
            Undo.SetCurrentGroupName("Remove module from vehicle");
            var group = Undo.GetCurrentGroup();
            foreach (var component in components)
            {
                if (component == null) continue;
                var requiredBy = RequiredBy(component, components);
                if (requiredBy != null)
                {
                    Debug.LogWarning($"{component.GetType().Name} stays on {component.gameObject.name}: {requiredBy.GetType().Name} requires it.", component);
                    continue;
                }

                Undo.DestroyObjectImmediate(component);
            }

            Undo.CollapseUndoOperations(group);
        }

        // Another component on the same GameObject, not being removed, whose [RequireComponent] names this one's type.
        internal static Component RequiredBy(Component component, ICollection<Component> removing)
        {
            var type = component.GetType();
            foreach (var other in component.GetComponents<Component>())
            {
                if (other == null || other == component || removing.Contains(other)) continue;
                foreach (RequireComponent require in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                {
                    if ((require.m_Type0 != null && require.m_Type0.IsAssignableFrom(type))
                        || (require.m_Type1 != null && require.m_Type1.IsAssignableFrom(type))
                        || (require.m_Type2 != null && require.m_Type2.IsAssignableFrom(type)))
                    {
                        return other;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// An inline panel the hub shows under the module's row, or null. For modules set up outside the vehicle (the
        /// Terrain integration lists the scene's Terrains and edits their maps here).
        /// </summary>
        public virtual VisualElement CreateConfigurationPanel(MidgardDriveVehicle chassis) => null;

        /// <summary>
        /// The cards this module adds to the hub's tabs (one per runtime component it can turn on, or a panel). The hub
        /// shows them only while the module is installed; each card adds, removes and edits its component in place.
        /// </summary>
        public virtual IEnumerable<VehicleHubFeature> GetHubFeatures(MidgardDriveVehicle chassis) => Array.Empty<VehicleHubFeature>();

        /// <summary>
        /// The power and torque of a vehicle this module drives (an engine model replaces the LITE drive rule). Return false
        /// when the module does not drive this vehicle; the hub then shows the LITE rating.
        /// </summary>
        public virtual bool TryRatePerformance(MidgardDriveVehicle vehicle, out VehiclePerformance performance)
        {
            performance = default;
            return false;
        }

        /// <summary>Configuration problems of an enabled module (rule MOD001, "installed but not configured").</summary>
        public virtual void ValidateConfiguration(MidgardDriveVehicle chassis, List<ValidationIssue> issues) { }

        /// <summary>Rows for the Play Mode debug panel, e.g. health and ammunition.</summary>
        public virtual void AppendDebugRows(MidgardDriveVehicle chassis, List<KeyValuePair<string, string>> rows) { }

        /// <summary>
        /// The live debug panel the hub shows in its Debug section, or null. The PRO tier provides it; without one the
        /// hub shows the log switches and a note.
        /// </summary>
        public virtual VisualElement CreateDebugPanel(MidgardDriveVehicle chassis) => null;
    }

    /// <summary>A module the product knows about, whether or not it is installed.</summary>
    public readonly struct VehicleModuleInfo
    {
        public VehicleModuleInfo(string id, string displayName, string summary, string documentationUrl)
        {
            Id = id;
            DisplayName = displayName;
            Summary = summary;
            DocumentationUrl = documentationUrl;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public string Summary { get; }
        public string DocumentationUrl { get; }
    }

    /// <summary>One row of the Modules panel.</summary>
    public readonly struct VehicleModuleStatus
    {
        public VehicleModuleStatus(VehicleModuleInfo info, VehicleModuleDescriptor descriptor, VehicleModuleState state)
        {
            Info = info;
            Descriptor = descriptor;
            State = state;
        }

        public VehicleModuleInfo Info { get; }

        /// <summary>Null when the module is not installed.</summary>
        public VehicleModuleDescriptor Descriptor { get; }
        public VehicleModuleState State { get; }
    }

    /// <summary>The modules of the product and their state on a vehicle.</summary>
    public static class VehicleModuleCatalog
    {
        public const string InputSystemId = "lafinca.vehicles.inputsystem";
        /// <summary>The PRO tier (LaFinca.Vehicles.Pro), imported on top of LITE.</summary>
        public const string ProId = "lafinca.vehicles.pro";
        public const string TerrainId = "lafinca.vehicles.terrain";
        public const string CombatKitId = "lafinca.vehicles.combatkit";

        /// <summary>Every module the product ships or documents. Order = display order.</summary>
        public static readonly IReadOnlyList<VehicleModuleInfo> Known = new[]
        {
            new VehicleModuleInfo(InputSystemId, "Input System",
                "Player driving through Input System actions (Vehicle Locomotion Input Reader).",
                VehicleDocumentationLinks.InputSystemIntegration),
            // The PRO row. Installed = its Editor assembly compiled; Enabled = the vehicle uses a PRO component or a
            // Drift Profile.
            new VehicleModuleInfo(ProId, "PRO",
                "Drift profiles, grip by surface material, advanced suspension, the live debug panel and the Arcade and Heavy presets.",
                VehicleDocumentationLinks.Pro),
            new VehicleModuleInfo(TerrainId, "Terrain Surfaces",
                "PRO: surface categories and profiles read from Terrain layers (set up on the Terrain, not on the vehicle).",
                VehicleDocumentationLinks.TerrainIntegration),
            new VehicleModuleInfo(CombatKitId, "Combat Kit",
                "In development: health, collision damage, weapons, mounts and pickups on top of LITE.",
                VehicleDocumentationLinks.CombatKit),
        };

        private static Dictionary<string, VehicleModuleDescriptor> _installed;

        /// <summary>Descriptors found in the project, by id.</summary>
        public static IReadOnlyDictionary<string, VehicleModuleDescriptor> Installed
        {
            get
            {
                if (_installed == null)
                {
                    _installed = new Dictionary<string, VehicleModuleDescriptor>(StringComparer.Ordinal);
                    foreach (var type in TypeCache.GetTypesDerivedFrom<VehicleModuleDescriptor>()
                                 .Where(type => !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) != null)   // test doubles with arguments are skipped
                                 .OrderBy(type => type.FullName, StringComparer.Ordinal))
                    {
                        var descriptor = (VehicleModuleDescriptor)Activator.CreateInstance(type);
                        if (!_installed.ContainsKey(descriptor.Id)) _installed.Add(descriptor.Id, descriptor);
                    }
                }

                return _installed;
            }
        }

        /// <summary>Pure rule of the three states.</summary>
        public static VehicleModuleState ResolveState(bool installed, bool enabledOnVehicle)
        {
            if (!installed) return VehicleModuleState.NotInstalled;
            return enabledOnVehicle ? VehicleModuleState.Enabled : VehicleModuleState.InstalledDisabled;
        }

        public static List<VehicleModuleStatus> GetStatuses(MidgardDriveVehicle chassis) =>
            GetStatuses(chassis, Installed);

        internal static List<VehicleModuleStatus> GetStatuses(MidgardDriveVehicle chassis,
            IReadOnlyDictionary<string, VehicleModuleDescriptor> installed)
        {
            var statuses = new List<VehicleModuleStatus>();
            foreach (var info in Known)
            {
                installed.TryGetValue(info.Id, out var descriptor);
                var enabled = descriptor != null && chassis != null && descriptor.IsEnabledOn(chassis);
                statuses.Add(new VehicleModuleStatus(info, descriptor, ResolveState(descriptor != null, enabled)));
            }

            return statuses;
        }

        public static string Describe(VehicleModuleState state) => state switch
        {
            VehicleModuleState.NotInstalled => "Not installed",
            VehicleModuleState.InstalledDisabled => "Installed - disabled",
            VehicleModuleState.Enabled => "Enabled",
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
        };
    }
}
