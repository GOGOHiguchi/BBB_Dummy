using UnityEngine;

namespace LaFinca.Vehicles
{
    /// <summary>
    /// Keeps a camera that follows a vehicle out of the ground and out of walls. A follow camera sits at a fixed height above
    /// the vehicle along world up, so on a descent the slope behind the vehicle can rise above it and the camera would see
    /// from inside the ground. Two steps:
    /// <list type="number">
    /// <item>pull in: from a point above the vehicle towards the wanted camera position, the camera stops short of the first
    /// surface in between (the vehicle's own colliders and triggers do not count);</item>
    /// <item>floor: the camera stays at least a minimum height above the surface under it.</item>
    /// </list>
    /// <see cref="Resolve"/> is the decision without physics; <see cref="Apply"/> measures the scene and calls it.
    /// </summary>
    public static class VehicleCameraClearance
    {
        /// <summary>No surface found.</summary>
        public const float None = float.PositiveInfinity;

        private static readonly RaycastHit[] Hits = new RaycastHit[32];

        /// <summary>
        /// The camera position kept clear. <paramref name="obstacleDistance"/> is the distance from <paramref name="pivot"/>
        /// to the first surface towards <paramref name="desired"/> (<see cref="None"/> when the way is free);
        /// <paramref name="groundHeight"/> is the height of the surface under the result (<see cref="float.NegativeInfinity"/>
        /// when there is none).
        /// </summary>
        public static Vector3 Resolve(Vector3 pivot, Vector3 desired, float obstacleDistance, float groundHeight, float margin, float minHeight)
        {
            Vector3 position = PullIn(pivot, desired, obstacleDistance, margin);
            return Floor(position, groundHeight, minHeight);
        }

        /// <summary>Step 1: the point short of the first surface between the pivot and the wanted position.</summary>
        public static Vector3 PullIn(Vector3 pivot, Vector3 desired, float obstacleDistance, float margin)
        {
            Vector3 way = desired - pivot;
            float length = way.magnitude;
            if (length < 1e-4f || obstacleDistance >= length) return desired;
            return pivot + way / length * Mathf.Max(0f, obstacleDistance - Mathf.Max(0f, margin));
        }

        /// <summary>Step 2: the position raised to <paramref name="minHeight"/> above the ground under it (never lowered).</summary>
        public static Vector3 Floor(Vector3 position, float groundHeight, float minHeight)
        {
            if (float.IsNegativeInfinity(groundHeight) || float.IsNaN(groundHeight)) return position;
            position.y = Mathf.Max(position.y, groundHeight + Mathf.Max(0f, minHeight));
            return position;
        }

        /// <summary>
        /// Both steps against the scene's colliders on <paramref name="mask"/>, ignoring <paramref name="vehicle"/>'s own
        /// colliders and every trigger.
        /// </summary>
        public static Vector3 Apply(Vector3 pivot, Vector3 desired, Transform vehicle, LayerMask mask, float margin, float minHeight)
        {
            Vector3 way = desired - pivot;
            float obstacle = Nearest(pivot, way, way.magnitude, vehicle, mask);
            Vector3 pulled = PullIn(pivot, desired, obstacle, margin);
            return Floor(pulled, GroundHeight(pulled, pivot, vehicle, mask), minHeight);
        }

        /// <summary>Step 2 alone for a camera already placed (after smoothing): raises it when it is too low.</summary>
        public static Vector3 KeepAboveGround(Vector3 position, Vector3 pivot, Transform vehicle, LayerMask mask, float minHeight) =>
            Floor(position, GroundHeight(position, pivot, vehicle, mask), minHeight);

        /// <summary>The height of the surface under <paramref name="position"/>, searched from no higher than just above
        /// the higher of the position and the pivot (so a roof over the vehicle does not count); negative infinity when none.</summary>
        public static float GroundHeight(Vector3 position, Vector3 pivot, Transform vehicle, LayerMask mask)
        {
            var from = new Vector3(position.x, Mathf.Max(position.y, pivot.y) + 0.5f, position.z);
            float distance = Nearest(from, Vector3.down, 500f, vehicle, mask);
            return float.IsPositiveInfinity(distance) ? float.NegativeInfinity : from.y - distance;
        }

        private static float Nearest(Vector3 origin, Vector3 direction, float length, Transform vehicle, LayerMask mask)
        {
            if (length < 1e-4f) return None;
            int count = Physics.RaycastNonAlloc(origin, direction.normalized, Hits, length, mask, QueryTriggerInteraction.Ignore);
            float nearest = None;
            for (int i = 0; i < count; i++)
            {
                Collider hit = Hits[i].collider;
                if (hit == null || vehicle != null && hit.transform.IsChildOf(vehicle)) continue;
                if (Hits[i].distance < nearest) nearest = Hits[i].distance;
            }
            return nearest;
        }
    }
}
