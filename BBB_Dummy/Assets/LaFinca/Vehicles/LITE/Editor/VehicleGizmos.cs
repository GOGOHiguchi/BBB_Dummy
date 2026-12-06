using UnityEditor;
using UnityEngine;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// Selection gizmos of the Vehicle Core: forward axis, centre of mass, each wheel at its rest position with its
    /// axle role, the suspension travel and the ride height down to the ground, and the mount points. Drawn only while
    /// the vehicle (or the object itself) is selected; nothing is drawn in the Game view or in builds.
    /// </summary>
    internal static class VehicleGizmos
    {
        private static readonly Color FrontColor = new Color(0.35f, 0.85f, 0.45f);
        private static readonly Color RearColor = new Color(0.95f, 0.6f, 0.2f);
        private static readonly Color TravelColor = new Color(0.3f, 0.75f, 0.95f);
        private static readonly Color CenterOfMassColor = new Color(1f, 0.85f, 0.2f);
        private static readonly Color MountColor = new Color(0.85f, 0.45f, 0.95f);

        [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy)]
        private static void DrawMotor(WheelColliderVehicleMotor motor, GizmoType gizmoType)
        {
            var transform = motor.transform;
            var chassis = motor.GetComponent<MidgardDriveVehicle>();
            var serializedMotor = new SerializedObject(motor);

            // Forward axis: the motor drives along +Z.
            var origin = transform.position + transform.up * 0.5f;
            var size = HandleUtility.GetHandleSize(origin) * 0.8f;
            Handles.color = Color.cyan;
            Handles.ArrowHandleCap(0, origin, Quaternion.LookRotation(transform.forward, transform.up), size, EventType.Repaint);
            Handles.Label(origin + transform.forward * size, "Forward (+Z)");

            // Centre of mass, as the motor will write it.
            var centerOfMass = transform.TransformPoint(serializedMotor.FindProperty("centerOfMass").vector3Value);
            Gizmos.color = CenterOfMassColor;
            Gizmos.DrawSphere(centerOfMass, HandleUtility.GetHandleSize(centerOfMass) * 0.08f);
            Handles.color = CenterOfMassColor;
            Handles.Label(centerOfMass + transform.up * 0.15f, "Center of mass");

            foreach (var wheel in motor.GetComponentsInChildren<VehicleWheelBinding>(true))
            {
                DrawWheel(motor, chassis, wheel);
            }
        }

        private static void DrawWheel(WheelColliderVehicleMotor motor, MidgardDriveVehicle chassis, VehicleWheelBinding wheel)
        {
            var collider = wheel.WheelCollider != null ? wheel.WheelCollider : wheel.GetComponent<WheelCollider>();
            if (collider == null) return;

            var serializedWheel = new SerializedObject(wheel);
            var radius = serializedWheel.FindProperty("radius").floatValue;
            float travel, target;
            if (motor.TryGetDerivedWheelSuspension(wheel, out var report))
            {
                travel = report.TravelDistance;
                target = report.TargetPosition;
            }
            else
            {
                travel = serializedWheel.FindProperty("suspensionDistance").floatValue;
                target = serializedWheel.FindProperty("suspensionTargetPosition").floatValue;
            }

            var up = collider.transform.up;
            var mount = collider.transform.TransformPoint(collider.center);
            var extended = mount - up * travel;
            var rest = mount - up * travel * (1f - Mathf.Clamp01(target));
            var axle = motor.ResolveWheelAxle(wheel);
            var axleColor = axle == VehicleAxle.Front ? FrontColor : RearColor;

            // Suspension travel: mount to fully extended, with the rest position marked.
            Handles.color = TravelColor;
            Handles.DrawLine(mount, extended, 2f);
            Handles.DrawWireDisc(rest, up, radius * 0.15f);

            // The wheel at rest, in the chassis' side plane.
            Handles.color = axleColor;
            Handles.DrawWireDisc(rest, motor.transform.right, radius, wheel.CanDrive ? 3f : 1.5f);

            // Ride height: the tyre bottom at rest against the bottom of the chassis body (rule VEH008).
            if (chassis != null && RideHeightProbe.TryMeasureMountHeight(chassis, wheel, out var mountHeight))
            {
                var bodyBottom = mount - up * mountHeight;
                var tyreBottom = rest - up * radius;
                var reaches = RideHeightValidation.Evaluate(mountHeight, radius, travel, target).WheelReachesGroundAtRest;
                Handles.color = reaches ? FrontColor : Color.red;
                Handles.DrawDottedLine(tyreBottom, bodyBottom, 3f);
                Handles.DrawWireDisc(bodyBottom, up, radius * 0.3f);
            }

            var role = $"{axle}" + (wheel.CanDrive ? " · drive" : string.Empty) + (wheel.CanSteer ? " · steer" : string.Empty)
                       + (wheel.CanBrake ? " · brake" : string.Empty);
            Handles.color = axleColor;
            Handles.Label(rest + up * (radius + 0.1f), role);
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy)]
        private static void DrawMountPoint(VehicleMountPoint mountPoint, GizmoType gizmoType)
        {
            var point = mountPoint.AttachPoint;
            var size = HandleUtility.GetHandleSize(point.position) * 0.1f;
            Gizmos.color = MountColor;
            Gizmos.matrix = Matrix4x4.TRS(point.position, point.rotation, Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, Vector3.one * size * 2f);
            Gizmos.matrix = Matrix4x4.identity;
            Handles.color = MountColor;
            Handles.Label(point.position + point.up * size * 2f,
                string.IsNullOrEmpty(mountPoint.MountId) ? "Mount (no id)" : "Mount: " + mountPoint.MountId);
        }
    }
}
