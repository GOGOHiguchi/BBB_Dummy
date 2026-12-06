using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// The Midgard Drive Vehicle hub: one Inspector to configure mass, drive, steering, brakes, wheels, suspension and
    /// handling without opening the motor or the wheels. It is a configuration facade: every field is the real field of
    /// the definition, the motor or the wheels, bound through its own SerializedObject. The runtime stays in small
    /// components. A header with the setup status and summary tiles sits above tabs; each tab groups its fields in cards
    /// that say what they are for.
    /// </summary>
    [CustomEditor(typeof(MidgardDriveVehicle))]
    internal sealed class MidgardDriveVehicleEditor : UnityEditor.Editor
    {
        private readonly List<UnityEditor.Editor> _owned = new List<UnityEditor.Editor>();
        private VisualElement _root;
        private Object _builtDefinition;
        private bool _builtProfileOn;
        private int _builtWheelSignature;
        private int _builtComponentSignature;
        private InspectorStyle.Tabs _tabs;
        private Label _pill, _massValue, _speedValue, _speedHint, _driveValue, _steeringValue, _wheelsValue;
        private Label _powerValue, _powerHint, _wheelTorqueValue, _engineTorqueValue, _engineTorqueHint, _performanceBasis;
        private VisualElement _engineTorqueTile;

        private MidgardDriveVehicle Chassis => (MidgardDriveVehicle)target;

        // One line under each card title, for someone who tunes without reading code.
        private static readonly Dictionary<string, string> CardText = new Dictionary<string, string>
        {
            ["Mass"] = "How heavy the vehicle is and where its weight sits. A lower centre of mass rolls less.",
            ["Drive"] = "Top speed and how quickly the vehicle gets there.",
            ["Steering"] = "How fast the wheels turn, and how far at low and at high speed.",
            ["Brakes"] = "How strongly the vehicle stops.",
            ["Handling"] = "How the vehicle holds the road: grip and stability.",
        };

        // Tabs only add-ons fill, in this order, between Handling and Modules.
        private static readonly string[] AddOnTabOrder = VehicleHubLayout.AddOnTabs;
        private static readonly string[] CoreTabsAfter = { "Modules", "Advanced", "Debug" };

        private static readonly Dictionary<string, string> AddOnTabText = new Dictionary<string, string>
        {
            ["Surfaces"] = "How the vehicle reacts to the ground, and the ground surfaces, Terrains and tyre marks of the scene.",
            ["Input"] = "Player controls: the actions each reader uses and their keys and buttons.",
            ["Feel"] = "Sound, lights, wheel effects, camera and rumble.",
        };

        private static List<VehicleHubFeature> CollectFeatures(MidgardDriveVehicle chassis)
        {
            var features = new List<VehicleHubFeature>();
            foreach (var descriptor in VehicleModuleCatalog.Installed.Values)
            {
                try
                {
                    features.AddRange(descriptor.GetHubFeatures(chassis) ?? Enumerable.Empty<VehicleHubFeature>());
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Midgard Drive: {descriptor.Id} hub cards failed: {exception.Message}");
                }
            }

            return features;
        }

        // Components on the vehicle root: adding or removing one (the Add Component menu, Undo) rebuilds the hub cards.
        private int ComponentSignature()
        {
            var hash = 17;
            foreach (var component in Chassis.GetComponents<Component>())
            {
                hash = hash * 31 + (component != null ? component.GetInstanceID() : 0);
                hash = hash * 31 + (component != null ? (int)component.hideFlags : 0);
            }

            return hash;
        }

        private const string AxleRoleText ="Which of these wheels drive, steer and brake. A dash means the wheels differ.";
        private const string AxleSuspensionText = "Spring, damper and travel of every wheel on this axle.";

        public override VisualElement CreateInspectorGUI()
        {
            _root = new VisualElement();
            _root.AddToClassList("lafinca-vehicle-hub");
            InspectorStyle.Apply(_root);
            Build();
            // Rebuild when what decides the layout changes: the definition, the axle-profile toggle, the wheel set.
            _root.schedule.Execute(RebuildIfLayoutChanged).Every(500);
            _root.schedule.Execute(RefreshTiles).Every(500);
            return _root;
        }

        private void OnDisable() => DestroyOwned();

        private void DestroyOwned()
        {
            foreach (var editor in _owned)
            {
                if (editor != null) DestroyImmediate(editor);
            }

            _owned.Clear();
        }

        private void RebuildIfLayoutChanged()
        {
            if (target == null) return;
            var motor = Chassis.GetComponent<WheelColliderVehicleMotor>();
            if (Chassis.Definition != _builtDefinition
                || (motor != null && motor.SuspensionProfileEnabled) != _builtProfileOn
                || WheelSignature() != _builtWheelSignature
                || ComponentSignature() != _builtComponentSignature)
            {
                Build();
            }
        }

        private int WheelSignature()
        {
            var motor = Chassis.GetComponent<WheelColliderVehicleMotor>();
            var hash = 17;
            foreach (var wheel in Chassis.GetComponentsInChildren<VehicleWheelBinding>(true))
            {
                hash = hash * 31 + wheel.GetInstanceID();
                hash = hash * 31 + (motor != null ? (int)motor.ResolveWheelAxle(wheel) : 0);
            }

            return hash;
        }

        private void Build()
        {
            DestroyOwned();
            _root.Clear();

            var chassis = Chassis;
            var definition = chassis.Definition;
            var motor = chassis.GetComponent<WheelColliderVehicleMotor>();
            var wheels = chassis.GetComponentsInChildren<VehicleWheelBinding>(true);
            _builtDefinition = definition;
            _builtProfileOn = motor != null && motor.SuspensionProfileEnabled;
            _builtWheelSignature = WheelSignature();
            _builtComponentSignature = ComponentSignature();

            var front = motor != null ? wheels.Where(w => motor.ResolveWheelAxle(w) == VehicleAxle.Front).ToArray() : new VehicleWheelBinding[0];
            var rear = motor != null ? wheels.Where(w => motor.ResolveWheelAxle(w) == VehicleAxle.Rear).ToArray() : new VehicleWheelBinding[0];

            var validation = new ValidationPanel(() => VehicleValidator.ValidateVehicle(chassis));

            // Header: what this is, which vehicle, and its setup status at a glance.
            var subtitle = definition != null ? "Definition: " + definition.name : "No Vehicle Definition assigned";
            _root.Add(InspectorStyle.Header("MIDGARD DRIVE", chassis.name, subtitle, out _pill, out var actions));
            actions.Add(InspectorStyle.Action("Setup Vehicle...", "Open the Setup Vehicle window for this object.",
                () => VehicleSetupWindow.Open(chassis.gameObject), primary: wheels.Length == 0));
            actions.Add(InspectorStyle.Action("Validate", "Run the setup checks and show them.", () =>
            {
                validation.Refresh();
                _tabs.Select("Overview");
            }));
            actions.Add(InspectorStyle.Action("Documentation", "Open the Midgard Drive documentation.", VehicleProductMenu.OpenShippedDocumentation));

            // The motor and the add-on components are edited here; their own Inspectors can be hidden to keep one place.
            var managed = HubManagedComponents.On(chassis, CollectFeatures(chassis));
            if (managed.Count > 0)
            {
                var hidden = HubManagedComponents.AnyHidden(managed);
                actions.Add(InspectorStyle.Action(hidden ? "Show components" : "Hide components",
                    hidden
                        ? "Show the motor and the add-on components in the Inspector again."
                        : $"Hide the {managed.Count} components this hub edits (motor and add-ons) from the Inspector. They keep working; Show components brings them back.",
                    () =>
                    {
                        HubManagedComponents.SetHidden(managed, !hidden);
                        Build();
                    }));
            }

            _root.Add(BuildTiles());
            if (EditorApplication.isPlaying) _root.Add(PlayModeBanner(chassis, definition, motor, wheels));

            _tabs = new InspectorStyle.Tabs("lafinca-hub-tab");
            _root.Add(_tabs.Bar);
            _root.Add(_tabs.Pages);
            // Cards of the installed modules; a tab named only by a module (Input, Feel) is added before Modules.
            var features = CollectFeatures(chassis);
            var pages = new Dictionary<string, VisualElement>();
            VisualElement Page(string name, string tooltip) => pages[name] = _tabs.Add(name, tooltip);
            BuildOverview(Page("Overview", "Definition, setup checks and getting started."), chassis, definition, motor, wheels, validation);
            BuildPhysics(Page("Physics", "Mass, speed, steering and brakes."), definition, motor);
            BuildWheels(Page("Wheels", "Wheel roles per axle and each wheel."), motor, wheels, front, rear);
            BuildSuspension(Page("Suspension", "Springs, dampers and travel."), motor, wheels, front, rear);
            BuildHandling(Page("Handling", "Grip and stability."), definition, motor);
            foreach (var tab in features.Select(feature => feature.Tab).Distinct().Where(tab => !pages.ContainsKey(tab) && !CoreTabsAfter.Contains(tab))
                         .OrderBy(tab => Array.IndexOf(AddOnTabOrder, tab) < 0 ? int.MaxValue : Array.IndexOf(AddOnTabOrder, tab)))
            {
                Page(tab, AddOnTabText.TryGetValue(tab, out var text) ? text : null);
            }

            BuildModules(Page("Modules", "Optional parts: add them to this vehicle."), chassis);
            BuildAdvanced(Page("Advanced", "Expert settings; the defaults suit a typical car."), chassis, definition, motor);
            BuildDebug(Page("Debug", "Logs and the live debug panel."), chassis, definition, motor);
            foreach (var group in features.GroupBy(feature => feature.Tab))
            {
                var page = pages[group.Key];
                var heading = VehicleHubLayout.AddOnTabs.Contains(group.Key) ? null : InspectorStyle.Text("ADD-ONS", "md-section-label");
                if (heading != null) page.Add(heading);
                foreach (var feature in group.OrderBy(feature => feature.Order))
                {
                    try
                    {
                        page.Add(VehicleHubFeatureCard.Build(feature, chassis, Build));
                    }
                    catch (Exception exception)
                    {
                        page.Add(new HelpBox($"{feature.Title}: the card could not be drawn ({exception.Message}).", HelpBoxMessageType.Warning));
                    }
                }
            }

            var hiddenComponents = managed.Where(HubManagedComponents.IsHidden).ToList();
            if (hiddenComponents.Count > 0)
            {
                var card = InspectorStyle.Card("Hidden in the Inspector",
                    "Edited only here: " + string.Join(", ", hiddenComponents.Select(component => ObjectNames.NicifyVariableName(component.GetType().Name))) + ".");
                card.Add(InspectorStyle.Action("Show components", "Show them in the Inspector again.", () =>
                {
                    HubManagedComponents.SetHidden(hiddenComponents, false);
                    Build();
                }));
                pages["Overview"].Add(card);
            }

            _tabs.RestoreSelection();

            void UpdateStatus(IReadOnlyList<ValidationIssue> issues)
            {
                var (errors, warnings, infos) = VehicleValidator.Count(issues);
                InspectorStyle.SetStatus(_pill, errors, warnings, infos);
                _tabs.SetBadge("Overview", errors + warnings > 0 ? "● " + (errors + warnings) : null);
            }

            UpdateStatus(validation.Current);
            validation.Changed += UpdateStatus;
            RefreshTiles();
        }

        // ---- Summary tiles ----

        private VisualElement BuildTiles()
        {
            var tiles = new VisualElement();
            tiles.AddToClassList("md-tiles");
            tiles.Add(InspectorStyle.Tile("Mass", "-", "kg", out _massValue, out _));
            tiles.Add(InspectorStyle.Tile("Top speed", "-", "-", out _speedValue, out _speedHint));
            tiles.Add(InspectorStyle.Tile("Drive", "-", "driven wheels", out _driveValue, out _));
            tiles.Add(InspectorStyle.Tile("Steering", "-", "steered wheels", out _steeringValue, out _));
            tiles.Add(InspectorStyle.Tile("Wheels", "-", "front + rear", out _wheelsValue, out _));
            return tiles;
        }

        // ---- Overview: power and torque, derived from the drive model and refreshed with the tiles ----

        private VisualElement BuildPerformance()
        {
            var card = InspectorStyle.Card("Performance", "Power and torque from this vehicle's tuning (derived from the drive model, not measured on a road).");
            var tiles = new VisualElement();
            tiles.AddToClassList("md-tiles");
            tiles.Add(InspectorStyle.Tile("Power", "-", "-", out _powerValue, out _powerHint));
            tiles.Add(InspectorStyle.Tile("Wheel torque", "-", "at the driven wheels", out _wheelTorqueValue, out _));
            _engineTorqueTile = InspectorStyle.Tile("Engine torque", "-", "-", out _engineTorqueValue, out _engineTorqueHint);
            tiles.Add(_engineTorqueTile);
            card.Add(tiles);
            _performanceBasis = InspectorStyle.Text(string.Empty, "md-card-desc");
            card.Add(_performanceBasis);
            RefreshPerformance();
            return card;
        }

        private void RefreshPerformance()
        {
            if (target == null || _powerValue == null) return;
            if (!VehiclePerformanceRating.TryRate(Chassis, out var performance))
            {
                _powerValue.text = "-";
                _powerHint.text = "needs a definition and a motor";
                _wheelTorqueValue.text = "-";
                _engineTorqueTile.style.display = DisplayStyle.None;
                _performanceBasis.text = string.Empty;
                return;
            }

            _powerValue.text = Format(Mathf.Round(performance.Horsepower)) + " hp";
            _powerHint.text = Format(Mathf.Round(performance.Kilowatts)) + " kW";
            _wheelTorqueValue.text = Format(Mathf.Round(performance.WheelTorque)) + " N·m";
            var hasEngine = performance.EngineTorque > 0f;
            _engineTorqueTile.style.display = hasEngine ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasEngine)
            {
                _engineTorqueValue.text = Format(Mathf.Round(performance.EngineTorque)) + " N·m";
                _engineTorqueHint.text = "at " + Format(Mathf.Round(performance.EngineTorqueRpm / 100f) * 100f) + " rpm";
            }

            _performanceBasis.text = performance.Basis;
        }

        private void RefreshTiles()
        {
            RefreshPerformance();
            if (target == null || _massValue == null) return;
            var definition = Chassis.Definition;
            var motor = Chassis.GetComponent<WheelColliderVehicleMotor>();
            _massValue.text = definition != null ? Format(definition.Mass) : "-";
            _speedValue.text = definition != null ? Format(definition.MaxSpeed * 3.6f) + " km/h" : "-";
            _speedHint.text = definition != null ? Format(definition.MaxSpeed) + " m/s" : "no definition";
            if (motor != null)
            {
                var layout = motor.GetAxleLayout();
                _driveValue.text = Short(layout.Drive);
                _steeringValue.text = Short(layout.Steering);
                _wheelsValue.text = $"{layout.FrontWheelCount} + {layout.RearWheelCount}";
            }
            else
            {
                _driveValue.text = "-";
                _steeringValue.text = "-";
                _wheelsValue.text = "-";
            }
        }

        // ---- Overview: getting started, definition and sharing, setup checks ----

        private void BuildOverview(VisualElement page, MidgardDriveVehicle chassis, VehicleDefinition definition,
            WheelColliderVehicleMotor motor, VehicleWheelBinding[] wheels, ValidationPanel validation)
        {
            // An object that is not a vehicle yet gets the one-click setup first.
            if (wheels.Length == 0 && VehicleSetup.CheckTarget(chassis.gameObject) == null)
            {
                var start = InspectorStyle.Card("Get started", "This object has no wheels yet. Setup Vehicle builds the wheels, colliders and a " +
                                                                "Vehicle Definition from a preset, from your model or from scratch.");
                start.Add(InspectorStyle.Action("Setup Vehicle...", "Open the Setup Vehicle window for this object.",
                    () => VehicleSetupWindow.Open(chassis.gameObject), primary: true));
                page.Add(start);
            }

            page.Add(BuildPerformance());

            var card = InspectorStyle.Card("Vehicle Definition", "The asset that holds this vehicle's tuning: mass, speed, steering, brakes " +
                                                                 "and handling. Vehicles can share one.");
            card.Add(CensusSubsetEditor.Embed(_owned, new Object[] { chassis }, FieldCensus.For<MidgardDriveVehicle>(), new[] { "definition" }));
            if (definition != null)
            {
                var users = SharedAssetUsage.CountUsers(definition);
                var sharing = SharedAssetUsage.DescribeSharing(definition, users);
                if (sharing != null)
                {
                    card.Add(new HelpBox(sharing + " The Physics, Steering, Brakes and Handling values belong to that asset.",
                        HelpBoxMessageType.Warning));
                    card.Add(InspectorStyle.Action("Duplicate for this vehicle",
                        "Copy the Vehicle Definition next to the original and assign the copy to this vehicle only.", () =>
                        {
                            SharedAssetUsage.DuplicateForVehicle(chassis);
                            Build();
                        }));
                }
            }

            page.Add(card);

            var checks = InspectorStyle.Card("Setup checks", "Problems in this setup, with a one-click Fix when there is one.");
            checks.Add(validation);
            page.Add(checks);

            if (motor == null && chassis.TryGetComponent<IVehicleMotor>(out var customMotor))
            {
                page.Add(InspectorStyle.Note($"Motor: {customMotor.GetType().Name} (custom). The Wheels and Suspension tabs need a Wheel Collider Vehicle Motor."));
            }
        }

        // ---- Physics: mass, drive, steering, brakes, and the Rigidbody authority ----

        private void BuildPhysics(VisualElement section, VehicleDefinition definition, WheelColliderVehicleMotor motor)
        {
            if (definition == null)
            {
                section.Add(new HelpBox("Assign a Vehicle Definition (Overview tab) to edit mass, speed, acceleration, braking and steering speed.",
                    HelpBoxMessageType.Info));
            }

            AddSlots(section, "Physics", definition, motor);

            if (motor != null)
            {
                var entries = motor.GetRigidbodyAuthority();
                var replaced = entries.Count(entry => entry.ReplacesAuthoredValue);
                var card = InspectorStyle.Card("Set by the motor",
                    "The motor writes these to the Rigidbody when the game starts, so editing the Rigidbody has no effect. Use Edit to go to the field each value comes from.");
                var foldout = TieredInspector.Foldout(
                    $"{entries.Count} values" + (replaced > 0 ? $" ({replaced} differ from the component)" : string.Empty), true);
                foldout.viewDataKey = "lafinca-hub-rigidbody-authority";
                foreach (var entry in entries) foldout.Add(AuthorityRow(entry));
                card.Add(foldout);
                section.Add(card);
            }
        }

        // Read-only on purpose: the motor writes these at Play from other fields. Each row says where the value comes from
        // and, when that field is in this Inspector, jumps to it.
        private VisualElement AuthorityRow(VehicleRigidbodyAuthorityEntry entry)
        {
            var column = new VisualElement();
            column.AddToClassList("md-authority");
            var row = new VisualElement();
            row.AddToClassList("md-authority-row");
            row.Add(InspectorStyle.Text(ObjectNames.NicifyVariableName(entry.Property.ToString()), "md-authority-name"));
            var value = InspectorStyle.Text(entry.AppliedValue, "md-authority-value");
            value.tooltip = $"Value on the Rigidbody component now: {entry.AuthoredValue}. The motor applies {entry.AppliedValue} at Play.";
            row.Add(value);
            var (tab, where) = SourceTab(entry.Property);
            if (tab != null)
            {
                row.Add(InspectorStyle.Action("Edit →", $"Go to {where}, where this value is set.", () => _tabs.Select(tab)));
            }
            else
            {
                row.Add(InspectorStyle.Text("fixed", "md-authority-fixed"));
            }

            column.Add(row);
            var source = tab != null ? "Set in " + where : "Set by " + entry.Source;
            if (entry.ReplacesAuthoredValue) source += $"  ·  the Rigidbody component shows {entry.AuthoredValue}";
            column.Add(InspectorStyle.Text(source, "md-authority-source"));
            return column;
        }

        private static (string tab, string where) SourceTab(VehicleRigidbodyProperty property) => property switch
        {
            VehicleRigidbodyProperty.Mass => ("Physics", "Physics › Mass"),
            VehicleRigidbodyProperty.CenterOfMass => ("Physics", "Physics › Mass"),
            VehicleRigidbodyProperty.AngularDrag => ("Advanced", "Advanced › Motor · Physics"),
            VehicleRigidbodyProperty.ChassisPhysicMaterial => ("Advanced", "Advanced › Motor (chassis surface friction)"),
            _ => (null, null),
        };

        // ---- Wheels: per axle with per-wheel drill-down ----

        private void BuildWheels(VisualElement section, WheelColliderVehicleMotor motor, VehicleWheelBinding[] wheels,
            VehicleWheelBinding[] front, VehicleWheelBinding[] rear)
        {
            if (motor == null)
            {
                section.Add(new HelpBox("Wheels are edited here when the vehicle uses a Wheel Collider Vehicle Motor.", HelpBoxMessageType.Info));
                return;
            }

            if (wheels.Length == 0)
            {
                section.Add(new HelpBox("No wheels yet. Setup Vehicle (Overview tab) builds them, or add a child object with a Vehicle Wheel " +
                                        "Binding for each wheel.", HelpBoxMessageType.Warning));
                return;
            }

            AddAxle(section, "Front axle", front, AxleRoleSlots("Wheels/Front Axle"), AxleRoleText);
            AddAxle(section, "Rear axle", rear, AxleRoleSlots("Wheels/Rear Axle"), AxleRoleText);

            var card = InspectorStyle.Card("Individual wheels", "Each wheel on its own: tyre grip and curve, travel and overrides.");
            var drill = TieredInspector.Foldout($"{wheels.Length} wheels", false);
            drill.viewDataKey = "lafinca-hub-wheels-drilldown";
            foreach (var wheel in wheels)
            {
                var wheelFoldout = TieredInspector.Foldout($"{wheel.name} ({motor.ResolveWheelAxle(wheel)} axle)", false);
                wheelFoldout.viewDataKey = "lafinca-hub-wheel-" + wheel.GetInstanceID();
                var wheelEditor = CreateEditor(wheel);
                _owned.Add(wheelEditor);
                wheelFoldout.Add(InspectorStyle.Action("Select wheel", "Select this wheel in the Hierarchy.", () => Selection.activeObject = wheel));
                wheelFoldout.Add(new InspectorElement(wheelEditor));
                drill.Add(wheelFoldout);
            }

            card.Add(drill);
            section.Add(card);
        }

        private static string[] AxleRoleSlots(string section) =>
            VehicleHubLayout.DefaultSlots(true).Where(slot => slot.Section == section).Select(slot => slot.Path).ToArray();

        private void AddAxle(VisualElement section, string title, VehicleWheelBinding[] axleWheels, string[] paths, string description)
        {
            var card = InspectorStyle.Card($"{title}  ·  {axleWheels.Length} wheel{(axleWheels.Length == 1 ? string.Empty : "s")}", description);
            section.Add(card);
            if (axleWheels.Length == 0)
            {
                card.Add(InspectorStyle.Text("No wheel on this axle.", "md-empty"));
                return;
            }

            // One SerializedObject over every wheel of the axle: a field shows a dash when the wheels differ.
            card.Add(CensusSubsetEditor.Embed(_owned, axleWheels.Cast<Object>().ToArray(), FieldCensus.For<VehicleWheelBinding>(), paths));
        }

        // ---- Suspension: the winning path made explicit ----

        private void BuildSuspension(VisualElement section, WheelColliderVehicleMotor motor, VehicleWheelBinding[] wheels,
            VehicleWheelBinding[] front, VehicleWheelBinding[] rear)
        {
            if (motor == null || wheels.Length == 0)
            {
                section.Add(new HelpBox("Suspension is edited here once the vehicle has a Wheel Collider Vehicle Motor and wheels.", HelpBoxMessageType.Info));
                return;
            }

            var model = InspectorStyle.Card("Suspension model", motor.SuspensionProfileEnabled
                ? "Axle profiles: each axle's spring and damper come from a frequency and a damping ratio."
                : "Per wheel: each wheel uses its own spring and damper. Turn on Use Axle Profiles to tune by frequency instead.");
            model.Add(CensusSubsetEditor.Embed(_owned, new Object[] { motor }, FieldCensus.For<WheelColliderVehicleMotor>(), new[] { "suspensionProfileEnabled" }));
            section.Add(model);

            if (motor.SuspensionProfileEnabled)
            {
                const string profileText = "Higher frequency is stiffer; a damping ratio near 0.3 to 0.5 settles quickly without bouncing.";
                foreach (var (axle, prefix) in new[] { ("Front axle profile", "frontAxleSuspension."), ("Rear axle profile", "rearAxleSuspension.") })
                {
                    var profile = InspectorStyle.Card(axle, profileText);
                    profile.Add(CensusSubsetEditor.Embed(_owned, new Object[] { motor }, FieldCensus.For<WheelColliderVehicleMotor>(),
                        VehicleHubLayout.AxleProfilePaths.Where(path => path.StartsWith(prefix, System.StringComparison.Ordinal))));
                    section.Add(profile);
                }
            }
            else
            {
                AddAxle(section, "Front axle", front, VehicleHubLayout.WheelSuspensionPaths, AxleSuspensionText);
                AddAxle(section, "Rear axle", rear, VehicleHubLayout.WheelSuspensionPaths, AxleSuspensionText);
            }

            var effectiveCard = InspectorStyle.Card("What each wheel gets", "The spring, damper and travel each wheel ends up with (read-only).");
            var effective = TieredInspector.Foldout("Per wheel", false);
            effective.viewDataKey = "lafinca-hub-effective-suspension";
            foreach (var wheel in wheels) effective.Add(new Label(DescribeEffectiveSuspension(motor, wheel)) { style = { whiteSpace = WhiteSpace.Normal } });
            effectiveCard.Add(effective);
            section.Add(effectiveCard);
        }

        internal static string DescribeEffectiveSuspension(WheelColliderVehicleMotor motor, VehicleWheelBinding wheel)
        {
            if (motor.TryGetDerivedWheelSuspension(wheel, out var report))
            {
                var source = report.Source == VehicleWheelSuspensionSource.WheelOverride
                    ? "wheel override"
                    : $"{report.Axle.ToString().ToLowerInvariant()} axle profile";
                return $"{wheel.name}: {source}, {Format(report.FrequencyHz)} Hz, damping {Format(report.DampingRatio)} -> " +
                       $"spring {Format(report.Spring)} N/m, damper {Format(report.Damper)} N·s/m, travel {Format(report.TravelDistance)} m";
            }

            var serializedWheel = new SerializedObject(wheel);
            return $"{wheel.name}: wheel values, spring {Format(serializedWheel.FindProperty("suspensionSpring").floatValue)} N/m, " +
                   $"damper {Format(serializedWheel.FindProperty("suspensionDamper").floatValue)} N·s/m, " +
                   $"travel {Format(serializedWheel.FindProperty("suspensionDistance").floatValue)} m";
        }

        // ---- Handling ----

        private void BuildHandling(VisualElement section, VehicleDefinition definition, WheelColliderVehicleMotor motor)
        {
            var card = InspectorStyle.Card("Handling", CardDescription("Handling"));
            section.Add(card);
            AddSlots(card, "Handling", definition, motor);
        }

        // ---- Modules ----

        private void BuildModules(VisualElement page, MidgardDriveVehicle chassis)
        {
            var section = InspectorStyle.Card("Modules", "Optional parts of Midgard Drive. An installed module is added to this vehicle in one click.");
            page.Add(section);
            foreach (var status in VehicleModuleCatalog.GetStatuses(chassis))
            {
                var block = new VisualElement();
                block.AddToClassList("md-module");
                var row = new VisualElement();
                row.AddToClassList("md-module-row");
                row.Add(InspectorStyle.Text(status.Info.DisplayName, "md-module-name"));
                var chip = InspectorStyle.Text(VehicleModuleCatalog.Describe(status.State), "md-chip");
                row.Add(chip);
                var spacer = new VisualElement { style = { flexGrow = 1 } };
                row.Add(spacer);
                block.Add(row);
                block.Add(InspectorStyle.Text(status.Info.Summary, "md-module-summary"));
                var descriptor = status.Descriptor;
                switch (status.State)
                {
                    case VehicleModuleState.NotInstalled:
                        chip.AddToClassList("md-chip--none");
                        row.Add(InspectorStyle.Action("Documentation", "What this module adds.", () => Application.OpenURL(status.Info.DocumentationUrl)));
                        break;
                    case VehicleModuleState.InstalledDisabled when !descriptor.AppliesToVehicle:
                        chip.text = "Set up on Terrains";
                        chip.AddToClassList("md-chip--on");
                        break;
                    case VehicleModuleState.InstalledDisabled:
                        chip.text = "Off";
                        chip.AddToClassList("md-chip--off");
                        row.Add(InspectorStyle.Action("Add to vehicle", "Add the module's components to this vehicle (Undo reverts it).", () =>
                        {
                            var added = descriptor.Enable(chassis);
                            if (added != null) Selection.activeObject = added;
                            Build();
                        }, primary: true));
                        break;
                    case VehicleModuleState.Enabled:
                        chip.text = "On";
                        chip.AddToClassList("md-chip--on");
                        var configurationTarget = descriptor.GetConfigurationTarget(chassis);
                        var configure = InspectorStyle.Action("Configure", "Select the module's settings.", () =>
                        {
                            Selection.activeObject = configurationTarget;
                            EditorGUIUtility.PingObject(configurationTarget);
                        });
                        configure.SetEnabled(configurationTarget != null);
                        row.Add(configure);
                        if (descriptor.GetVehicleComponents(chassis).Any(component => component != null))
                        {
                            var name = status.Info.DisplayName;
                            row.Add(InspectorStyle.Action("Remove", $"Remove the {name} components from this vehicle (Undo reverts it).", () =>
                            {
                                if (!EditorUtility.DisplayDialog($"Remove {name} from this vehicle?",
                                        $"The {name} components are removed from {chassis.name}. Assets such as profiles and maps stay in the project. Undo reverts it.",
                                        "Remove", "Cancel"))
                                {
                                    return;
                                }

                                descriptor.Disable(chassis);
                                Build();
                            }));
                        }
                        else
                        {
                            block.Add(InspectorStyle.Text("On through an asset setting (for example the definition's Drift Profile), not a component; clear it there to turn the module off.",
                                "md-module-summary"));
                        }

                        break;
                }

                var panel = descriptor?.CreateConfigurationPanel(chassis);
                if (panel != null) block.Add(panel);
                section.Add(block);
            }
        }

        // ---- Advanced ----

        // Title and one-line explanation of each Advanced card, by census section of the motor.
        private static readonly Dictionary<string, (string title, string text)> AdvancedCards = new Dictionary<string, (string, string)>
        {
            ["Drive"] = ("Engine and reverse", "How much torque reaches the driven wheels, and how fast the car reverses."),
            ["Brakes"] = ("Brake torque", "Brake strength per unit of Braking, and the light brake that holds the car with no input."),
            ["Steering"] = ("Steering feel", "How quickly the wheels reach the steering angle, and how the limit falls with speed."),
            ["Handling"] = ("Handbrake and balance", "Drift on the handbrake, how grip comes back, and the front/rear balance of the anti-roll bar."),
            ["Stability"] = ("Downforce", "Extra push towards the ground that keeps the car planted at speed."),
            ["Surfaces"] = ("Downforce per surface", "How much of that downforce applies on each surface category."),
            ["Ramps and Climbing"] = ("Ramps and climbing", "Help to leave ramps and to climb slopes, per surface category."),
            ["Physics"] = ("Body physics", "Friction of the body against walls, spin damping, and who owns the Rigidbody settings."),
            ["Suspension"] = ("Axle geometry", "Weight split between the axles and the travel and rest point of each axle's suspension."),
            ["Recovery"] = ("Flip recovery", "When the car counts as overturned, and how it is put back on its wheels."),
        };

        private void BuildAdvanced(VisualElement section, MidgardDriveVehicle chassis, VehicleDefinition definition, WheelColliderVehicleMotor motor)
        {
            section.Add(InspectorStyle.Note("Expert settings: the defaults suit a typical car. Click a card to open it; the band on each slider is the usual range."));

            if (motor != null)
            {
                var motorCensus = FieldCensus.For<WheelColliderVehicleMotor>();
                var first = true;
                foreach (var group in motorCensus.Entries.Where(entry => entry.Tier == FieldTier.Advanced).GroupBy(entry => entry.Section))
                {
                    var (title, text) = AdvancedCards.TryGetValue(group.Key, out var card) ? card : (group.Key, null);
                    section.Add(InspectorStyle.CollapsibleCard(title, text, "lafinca-hub-advanced-" + group.Key, first, out var body));
                    body.Add(CensusSubsetEditor.Embed(_owned, new Object[] { motor }, motorCensus, group.Select(entry => entry.Path)));
                    first = false;
                }
            }

            var chassisCard = InspectorStyle.CollapsibleCard("References and mounts", "The visual root and the mount points of this vehicle.",
                "lafinca-hub-advanced-chassis", false, out var chassisBody);
            chassisBody.Add(CensusSubsetEditor.Embed(_owned, new Object[] { chassis }, FieldCensus.For<MidgardDriveVehicle>(), new[] { "visualRoot", "mounts" }));
            section.Add(chassisCard);

            if (definition != null)
            {
                var identity = InspectorStyle.CollapsibleCard("Identity", "The definition's id and display name.", "lafinca-hub-advanced-identity", false,
                    out var identityBody);
                identityBody.Add(CensusSubsetEditor.Embed(_owned, new Object[] { definition }, FieldCensus.For<VehicleDefinition>(), new[] { "id", "displayName" }));
                section.Add(identity);
            }

            section.Add(InspectorStyle.Note("Per-wheel settings (tyre grip and curve, travel, overrides) are in the Wheels tab, under Individual wheels."));
        }

        // ---- Debug ----

        private void BuildDebug(VisualElement page, MidgardDriveVehicle chassis, VehicleDefinition definition, WheelColliderVehicleMotor motor)
        {
            var section = InspectorStyle.Card("Logs and live data", "Log switches for this vehicle, and the live debug panel when it is installed.");
            page.Add(section);
            if (definition != null)
            {
                section.Add(CensusSubsetEditor.Embed(_owned, new Object[] { definition }, FieldCensus.For<VehicleDefinition>(), new[] { "showDebug" }));
            }

            if (motor != null)
            {
                section.Add(CensusSubsetEditor.Embed(_owned, new Object[] { motor }, FieldCensus.For<WheelColliderVehicleMotor>(), new[] { "showWheelDebug" }));
            }

            VisualElement panel = null;
            foreach (var descriptor in VehicleModuleCatalog.Installed.Values)
            {
                panel = descriptor.CreateDebugPanel(chassis);
                if (panel != null) break;
            }

            section.Add(panel ?? new HelpBox(
                "The live debug and telemetry panel (speed, wheel slip, surface, drive authority and add-on rows) is part of " +
                "Midgard Drive PRO. The log switches above work without it.", HelpBoxMessageType.Info));
        }

        // ---- shared ----

        // The hub slots of one section; each subsection becomes a card with its one-line explanation.
        private void AddSlots(VisualElement section, string sectionPrefix, VehicleDefinition definition, WheelColliderVehicleMotor motor)
        {
            var slots = VehicleHubLayout.DefaultSlots(motor != null && motor.SuspensionProfileEnabled)
                .Where(slot => slot.Section == sectionPrefix || slot.Section.StartsWith(sectionPrefix + "/"))
                .ToList();
            string currentSubsection = null;
            var container = section;
            var index = 0;
            while (index < slots.Count)
            {
                var slot = slots[index];
                var subsection = slot.Section.Contains("/") ? slot.Section.Substring(slot.Section.IndexOf('/') + 1) : null;
                if (subsection != null && subsection != currentSubsection)
                {
                    currentSubsection = subsection;
                    container = InspectorStyle.Card(subsection, CardDescription(subsection));
                    section.Add(container);
                    if (subsection == "Drive" && HasActiveDrivetrain(motor))
                    {
                        container.Add(InspectorStyle.Text("Engine and gearbox drives this vehicle: Acceleration scales the engine's peak " +
                            "torque (times the profile's Torque Scale) and Top Speed sets the final drive, so the car reaches it in top " +
                            "gear. The torque curve, gears and rev limiter are in Physics › Engine and gearbox.", "md-control-note"));
                    }
                }

                // Consecutive slots with the same owner share one embedded editor.
                var run = slots.Skip(index).TakeWhile(other => other.Owner == slot.Owner && other.Section == slot.Section).ToList();
                index += run.Count;
                Object owner = slot.Owner switch
                {
                    VehicleHubLayout.Owner.Definition => definition,
                    VehicleHubLayout.Owner.Motor => motor,
                    _ => null,
                };
                if (owner == null) continue;
                container.Add(CensusSubsetEditor.Embed(_owned, new[] { owner }, FieldCensus.For(VehicleHubLayout.OwnerType(slot.Owner)),
                    run.Select(item => item.Path)));
            }
        }

        // A drivetrain extension (the PRO Engine and gearbox) that is on: it replaces the LITE drive rule.
        private static bool HasActiveDrivetrain(WheelColliderVehicleMotor motor) =>
            motor != null && motor.GetComponent<IVehicleDrivetrain>() is Behaviour drivetrain && drivetrain.enabled;

        // ---- Play Mode: what is kept when Play Mode stops, live tuning, and whether this is the vehicle being driven ----

        private VisualElement PlayModeBanner(MidgardDriveVehicle chassis, VehicleDefinition definition, WheelColliderVehicleMotor motor,
            VehicleWheelBinding[] wheels)
        {
            var banner = new VisualElement();
            banner.AddToClassList("md-play");
            banner.Add(InspectorStyle.Text("PLAY MODE", "md-play-title"));
            banner.Add(InspectorStyle.Text(
                "The Vehicle Definition and the profiles are assets: Unity keeps their changes when Play Mode stops" +
                (PlayModeAssetChanges.KeepWithoutAsking ? " (you chose to keep them without being asked)." : ", and you will be asked to keep or revert them.") +
                " Component changes are lost when it stops. Mass, center of mass, suspension and wheels are applied again as you edit them.",
                "md-play-text"));
            if (PlayModeAssetChanges.KeepWithoutAsking)
            {
                banner.Add(InspectorStyle.Action("Ask me again", "Ask to keep or revert asset changes when Play Mode stops.", () =>
                {
                    PlayModeAssetChanges.KeepWithoutAsking = false;
                    Build();
                }));
            }

            var readers = CollectFeatures(chassis).Where(feature => feature.Tab == "Input" && feature.ComponentType != null)
                .Select(feature => chassis.GetComponent(feature.ComponentType) as Behaviour).Where(reader => reader != null).ToList();
            if (readers.Count > 0 && readers.All(reader => !reader.enabled))
            {
                banner.Add(InspectorStyle.Text("No input reader is on for this vehicle, so it is not the one being driven. In the demo, " +
                                               "choose it in the garage.", "md-play-warn"));
            }

            if (motor != null) TrackForReapply(definition, motor, wheels);
            return banner;
        }

        // The values the motor applies once at start-up: when one changes in Play Mode, the motor applies them again (once
        // per Inspector update, however many changed).
        private void TrackForReapply(VehicleDefinition definition, WheelColliderVehicleMotor motor, VehicleWheelBinding[] wheels)
        {
            var reapplyQueued = false;
            void Queue(SerializedProperty _)
            {
                if (reapplyQueued) return;
                reapplyQueued = true;
                _root.schedule.Execute(() =>
                {
                    reapplyQueued = false;
                    if (motor != null && EditorApplication.isPlaying) motor.ReapplySetup();
                });
            }

            void Track(Object target, params string[] paths)
            {
                if (target == null) return;
                var serializedTarget = new SerializedObject(target);
                foreach (var path in paths)
                {
                    var property = serializedTarget.FindProperty(path);
                    if (property != null) _root.TrackPropertyValue(property, Queue);
                }
            }

            Track(definition, "mass", "maxSpeed");  // top speed: a gearbox derives its final drive from it
            Track(motor, "centerOfMass", "angularDrag", "chassisSurfaceFriction", "suspensionProfileEnabled", "frontAxleMassShare",
                "frontAxleSuspension", "rearAxleSuspension");
            foreach (var wheel in wheels)
            {
                Track(wheel, "radius", "wheelMass", "suspensionSpring", "suspensionDamper", "suspensionDistance", "suspensionTargetPosition",
                    "suspensionForceAppPointDistance", "suspensionWheelDampingRate", "forwardFrictionStiffness", "sidewaysFrictionStiffness",
                    "sidewaysExtremumSlip", "sidewaysExtremumValue", "sidewaysAsymptoteSlip", "sidewaysAsymptoteValue");
            }
        }

        private static string CardDescription(string title) => CardText.TryGetValue(title, out var text) ? text : null;

        private static string Short(VehicleDriveLayout drive) => drive switch
        {
            VehicleDriveLayout.FrontWheelDrive => "FWD",
            VehicleDriveLayout.RearWheelDrive => "RWD",
            VehicleDriveLayout.AllWheelDrive => "AWD",
            _ => "None",
        };

        private static string Short(VehicleSteeringLayout steering) => steering switch
        {
            VehicleSteeringLayout.FrontSteering => "Front",
            VehicleSteeringLayout.RearSteering => "Rear",
            VehicleSteeringLayout.AllWheelSteering => "4WS",
            _ => "None",
        };

        internal static string Format(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
