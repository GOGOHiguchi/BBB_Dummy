using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// The motor's own Inspector stays compact: it is tuned from the Midgard Drive Vehicle hub on the same GameObject. Every
    /// field is still one click away in "All motor settings" (the tiered view).
    /// </summary>
    [CustomEditor(typeof(WheelColliderVehicleMotor)), CanEditMultipleObjects]
    internal sealed class WheelColliderVehicleMotorEditor : TieredComponentEditor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            InspectorStyle.Apply(root);
            var banner = new VisualElement();
            banner.AddToClassList("md-managed");
            banner.Add(InspectorStyle.Text("Edited in Midgard Drive  ›  Physics, Wheels, Suspension, Handling and Advanced", "md-managed-text"));
            var chassis = ((Component)target).GetComponent<MidgardDriveVehicle>();
            if (chassis != null)
            {
                banner.Add(InspectorStyle.Action("Open in hub", "Fold this component and open Midgard Drive.",
                    () => HubManagedComponentEditor.OpenHub(chassis, (Component)target), primary: true));
            }

            root.Add(banner);
            root.Add(new ValidationPanel(() => targets.Length == 1 ? VehicleValidator.ValidateObject(target) : new List<ValidationIssue>(),
                string.Empty));
            // Closed by default: the same fields are edited in the hub; open it only to check one directly.
            var all = TieredInspector.Foldout("All fields", false);
            all.viewDataKey = "lafinca-motor-all-fields";
            all.Add(TieredInspector.Build(serializedObject, FieldCensus.For<WheelColliderVehicleMotor>()));
            root.Add(all);
            return root;
        }
    }

    /// <summary>
    /// A wheel's Inspector: role and size first, the effective suspension with its winning path, and the override
    /// fields only while the override is on.
    /// </summary>
    [CustomEditor(typeof(VehicleWheelBinding)), CanEditMultipleObjects]
    internal sealed class VehicleWheelBindingEditor : TieredComponentEditor
    {
        protected override void BuildHeader(VisualElement root)
        {
            if (targets.Length != 1) return;
            var wheel = (VehicleWheelBinding)target;
            var motor = wheel.GetComponentInParent<WheelColliderVehicleMotor>();
            if (motor == null)
            {
                root.Add(new HelpBox("This wheel is not under a Wheel Collider Vehicle Motor, so nothing drives it.", HelpBoxMessageType.Warning));
                return;
            }

            var label = new Label(MidgardDriveVehicleEditor.DescribeEffectiveSuspension(motor, wheel)) { style = { whiteSpace = WhiteSpace.Normal } };
            label.tooltip = "Where this wheel's spring and damper come from at runtime.";
            var box = new VisualElement { style = { marginBottom = 4 } };
            box.Add(TieredInspector.SectionHeader($"Effective suspension ({motor.ResolveWheelAxle(wheel)} axle)"));
            box.Add(label);
            if (!motor.SuspensionProfileEnabled && wheel.TryGetSuspensionOverride(out _))
            {
                box.Add(new HelpBox("The suspension override on this wheel has no effect while the motor's axle profiles are off.", HelpBoxMessageType.Info));
            }

            box.schedule.Execute(() => label.text = MidgardDriveVehicleEditor.DescribeEffectiveSuspension(motor, wheel)).Every(500);
            root.Add(box);
        }
    }

    /// <summary>
    /// The Vehicle Definition Inspector: who shares the asset, a Duplicate action from any vehicle that uses it (in the
    /// hub), the mass check, and the tiered fields.
    /// </summary>
    [CustomEditor(typeof(VehicleDefinition)), CanEditMultipleObjects]
    internal sealed class VehicleDefinitionEditor : TieredComponentEditor
    {
        protected override void BuildHeader(VisualElement root)
        {
            if (targets.Length != 1) return;
            var definition = (VehicleDefinition)target;
            var sharing = SharedAssetUsage.DescribeSharing(definition, SharedAssetUsage.CountUsers(definition));
            if (sharing != null)
            {
                root.Add(new HelpBox(sharing + " To change one vehicle only, use \"Duplicate for this vehicle\" in its Midgard Drive Vehicle.",
                    HelpBoxMessageType.Warning));
            }
        }
    }

}
