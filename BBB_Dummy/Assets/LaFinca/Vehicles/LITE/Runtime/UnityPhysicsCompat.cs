using UnityEngine;

namespace LaFinca.Vehicles
{
    /// <summary>
    /// One place for the Rigidbody members Unity 6 renamed (velocity -> linearVelocity, drag -> linearDamping,
    /// angularDrag -> angularDamping). The Core compiles without obsolete-API warnings on Unity 2022.3 and on Unity 6;
    /// behavior is identical, only the member name differs. Internal: not product API. PhysicMaterial ->
    /// PhysicsMaterial is a type rename, handled by the file-level alias in WheelColliderVehicleMotor.
    /// </summary>
    internal static class UnityPhysicsCompat
    {
#if UNITY_6000_0_OR_NEWER
        public static Vector3 GetLinearVelocity(this Rigidbody body) => body.linearVelocity;
        public static void SetLinearVelocity(this Rigidbody body, Vector3 value) => body.linearVelocity = value;
        public static float GetLinearDamping(this Rigidbody body) => body.linearDamping;
        public static void SetLinearDamping(this Rigidbody body, float value) => body.linearDamping = value;
        public static float GetAngularDamping(this Rigidbody body) => body.angularDamping;
        public static void SetAngularDamping(this Rigidbody body, float value) => body.angularDamping = value;
#else
        public static Vector3 GetLinearVelocity(this Rigidbody body) => body.velocity;
        public static void SetLinearVelocity(this Rigidbody body, Vector3 value) => body.velocity = value;
        public static float GetLinearDamping(this Rigidbody body) => body.drag;
        public static void SetLinearDamping(this Rigidbody body, float value) => body.drag = value;
        public static float GetAngularDamping(this Rigidbody body) => body.angularDrag;
        public static void SetAngularDamping(this Rigidbody body, float value) => body.angularDrag = value;
#endif
    }
}
