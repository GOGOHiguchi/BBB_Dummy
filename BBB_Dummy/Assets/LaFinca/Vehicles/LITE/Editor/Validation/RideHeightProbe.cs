using UnityEngine;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// Measures how high a wheel's mount sits above the bottom of the chassis body, for the ride-height rule (VEH008).
    /// The body bottom stands in for the ground the car would sit on if its wheels did not hold it up, so the check does
    /// not depend on where the vehicle is placed (spawn points are often in the air) and works on prefab assets. Read-only:
    /// it uses the colliders' authored shapes, never the scene.
    /// </summary>
    internal static class RideHeightProbe
    {
        public static bool TryMeasureMountHeight(MidgardDriveVehicle chassis, VehicleWheelBinding wheel, out float mountHeight)
        {
            mountHeight = 0f;
            if (chassis == null || wheel == null) return false;
            if (!TryGetBodyBottom(chassis.transform, out var bottom)) return false;

            var collider = wheel.WheelCollider != null ? wheel.WheelCollider : wheel.GetComponent<WheelCollider>();
            var mount = collider != null ? collider.transform.TransformPoint(collider.center) : wheel.transform.position;
            mountHeight = chassis.transform.InverseTransformPoint(mount).y - bottom;
            return true;
        }

        /// <summary>
        /// Lowest point, along the chassis' up axis and in its local space, of the solid colliders on the chassis object
        /// (wheels and triggers excluded). False when the chassis has no such collider.
        /// </summary>
        internal static bool TryGetBodyBottom(Transform chassis, out float bottom)
        {
            bottom = float.MaxValue;
            foreach (var collider in chassis.GetComponents<Collider>())
            {
                if (collider == null || collider is WheelCollider || collider.isTrigger) continue;
                if (!TryGetLocalBounds(collider, out var bounds)) continue;
                for (var corner = 0; corner < 8; corner++)
                {
                    var local = new Vector3(
                        (corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                        (corner & 2) == 0 ? bounds.min.y : bounds.max.y,
                        (corner & 4) == 0 ? bounds.min.z : bounds.max.z);
                    var inChassis = chassis.InverseTransformPoint(collider.transform.TransformPoint(local));
                    if (inChassis.y < bottom) bottom = inChassis.y;
                }
            }

            return bottom != float.MaxValue;
        }

        private static bool TryGetLocalBounds(Collider collider, out Bounds bounds)
        {
            switch (collider)
            {
                case BoxCollider box:
                    bounds = new Bounds(box.center, box.size);
                    return true;
                case SphereCollider sphere:
                    bounds = new Bounds(sphere.center, Vector3.one * sphere.radius * 2f);
                    return true;
                case CapsuleCollider capsule:
                    var size = Vector3.one * capsule.radius * 2f;
                    size[capsule.direction] = Mathf.Max(capsule.height, capsule.radius * 2f);
                    bounds = new Bounds(capsule.center, size);
                    return true;
                case MeshCollider mesh when mesh.sharedMesh != null:
                    bounds = mesh.sharedMesh.bounds;
                    return true;
                default:
                    bounds = default;
                    return false;
            }
        }
    }
}
