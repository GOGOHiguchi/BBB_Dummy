using UnityEngine;

namespace LaFinca.Vehicles.Samples
{
    /// <summary>
    /// A light track prop (cone, drum, crate) that a car knocks away instead of stopping against it. Above a contact speed the
    /// prop is thrown along the car's travel with an upward bias, so the player sees it fly; below it, it is a loose rigid body
    /// the car pushes. Sample code: the vehicle package itself has no prop rules.
    /// </summary>
    [AddComponentMenu("Midgard Drive/Samples/Proving Ground Knockable")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ProvingGroundKnockable : MonoBehaviour
    {
        [SerializeField, Min(0f), Tooltip("Contact speed (m/s) from which the prop is thrown.")]
        private float throwSpeed = 3f;

        [SerializeField, Min(0f), Tooltip("Share of the car's speed the prop takes along the car's travel.")]
        private float carry = 0.9f;

        [SerializeField, Min(0f), Tooltip("Upward speed added per m/s of contact speed.")]
        private float lift = 0.35f;

        [SerializeField, Min(0f), Tooltip("Random spin, degrees per second at most.")]
        private float spin = 540f;

        private Rigidbody _body;
        private float _lastThrow = -10f;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (Time.time - _lastThrow < 0.3f) return;
            var car = collision.rigidbody != null ? collision.rigidbody.GetComponentInParent<MidgardDriveVehicle>() : null;
            if (car == null) return;
            float speed = collision.relativeVelocity.magnitude;
            if (speed < throwSpeed) return;

            Vector3 travel = Vector3.ProjectOnPlane(car.Velocity, Vector3.up);
            Vector3 away = Vector3.ProjectOnPlane(transform.position - collision.rigidbody.position, Vector3.up).normalized;
            Vector3 along = travel.sqrMagnitude > 0.01f ? travel * carry + away * (speed * 0.25f) : away * speed;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;   // a fast prop does not tunnel the ground
            Throw(along + Vector3.up * (speed * lift), Random.insideUnitSphere * (spin * Mathf.Deg2Rad));
            _lastThrow = Time.time;
        }

        // Unity 6 names it linearVelocity; the sample builds on both lines without warnings.
        private void Throw(Vector3 velocity, Vector3 angularVelocity)
        {
#if UNITY_6000_0_OR_NEWER
            _body.linearVelocity = velocity;
#else
            _body.velocity = velocity;
#endif
            _body.angularVelocity = angularVelocity;
        }
    }
}
