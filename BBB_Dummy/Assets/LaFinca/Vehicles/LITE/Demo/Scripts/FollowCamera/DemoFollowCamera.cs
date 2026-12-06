using UnityEngine;

namespace LaFinca.Vehicles.Samples
{
    /// <summary>
    /// A simple chase camera for your own scenes: stays behind and above the target and looks at it, out of the ground
    /// and walls (a slope rising behind the target on a descent). It needs no input package; put it on the Main Camera and
    /// set its Target to the vehicle.
    /// </summary>
    [AddComponentMenu("Midgard Drive/Demo/Follow Camera")]
    public sealed class DemoFollowCamera : MonoBehaviour
    {
        [SerializeField, Tooltip("The vehicle to follow.")] private Transform target;
        [SerializeField, Min(0f), Tooltip("Distance behind the target, in meters.")] private float distance = 8f;
        [SerializeField, Min(0f), Tooltip("Height above the target, in meters.")] private float height = 3f;
        [SerializeField, Min(0.1f), Tooltip("How quickly the camera catches up (higher is stiffer).")] private float followSharpness = 5f;
        [SerializeField, Tooltip("Keeps the camera out of the ground and walls between it and the target.")] private bool keepClear = true;
        [SerializeField, Min(0f), Tooltip("Gap kept to a surface between the target and the camera, in meters.")] private float clearanceMargin = 0.3f;
        [SerializeField, Min(0f), Tooltip("Lowest height of the camera above the ground under it, in meters.")] private float minGroundHeight = 0.6f;
        [SerializeField, Tooltip("Surfaces the camera keeps clear of.")] private LayerMask clearanceMask = Physics.DefaultRaycastLayers;

        public Transform Target
        {
            get => target;
            set => target = value;
        }

        private void LateUpdate()
        {
            if (target == null) return;
            var flatForward = Vector3.ProjectOnPlane(target.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.01f) flatForward = transform.forward;
            var desired = target.position - flatForward.normalized * distance + Vector3.up * height;
            Vector3 pivot = target.position + Vector3.up;
            if (keepClear) desired = VehicleCameraClearance.Apply(pivot, desired, target.root, clearanceMask, clearanceMargin, minGroundHeight);
            var blend = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desired, blend);
            if (keepClear) transform.position = VehicleCameraClearance.KeepAboveGround(transform.position, pivot, target.root, clearanceMask, minGroundHeight);
            transform.rotation = Quaternion.LookRotation(target.position + Vector3.up - transform.position, Vector3.up);
        }
    }
}
