using UnityEngine;

namespace LaFinca.Vehicles
{
    public enum VehicleContactPhase
    {
        Enter,
        Stay,
        Exit
    }

    public readonly struct VehicleContactEvent
    {
        public VehicleContactEvent(MidgardDriveVehicle vehicle, MidgardDriveVehicle counterpart,
            Collider collider, Vector3 normal, Vector3 point, Vector3 relativeVelocity,
            VehicleContactPhase phase)
        {
            Vehicle = vehicle;
            Counterpart = counterpart;
            Collider = collider;
            Normal = normal;
            Point = point;
            RelativeVelocity = relativeVelocity;
            Phase = phase;
            OtherBody = null;
            Impulse = Vector3.zero;
            HasContactPoint = false;
            IsStaticCounterpart = false;
            ForwardAlignment = 0f;
        }

        // The contact as physical facts BY VALUE. Unity reuses the Collision object after the callback
        // (m_ReuseCollisionCallbacks: 1, V-04), so a consumer that keeps the event must never need the Collision. The
        // chassis fills these from the callback, in the instant of the contact.
        public VehicleContactEvent(MidgardDriveVehicle vehicle, MidgardDriveVehicle counterpart,
            Collider collider, Vector3 normal, Vector3 point, Vector3 relativeVelocity,
            VehicleContactPhase phase, Rigidbody otherBody, Vector3 impulse, bool hasContactPoint,
            bool isStaticCounterpart, float forwardAlignment)
        {
            Vehicle = vehicle;
            Counterpart = counterpart;
            Collider = collider;
            Normal = normal;
            Point = point;
            RelativeVelocity = relativeVelocity;
            Phase = phase;
            OtherBody = otherBody;
            Impulse = impulse;
            HasContactPoint = hasContactPoint;
            IsStaticCounterpart = isStaticCounterpart;
            ForwardAlignment = forwardAlignment;
        }

        public MidgardDriveVehicle Vehicle { get; }
        public MidgardDriveVehicle Counterpart { get; }
        public Collider Collider { get; }
        public Vector3 Normal { get; }
        public Vector3 Point { get; }
        public Vector3 RelativeVelocity { get; }
        public float RelativeSpeed => RelativeVelocity.magnitude;
        public VehicleContactPhase Phase { get; }

        /// <summary>The other body (<c>collision.rigidbody</c>); null for static geometry.</summary>
        public Rigidbody OtherBody { get; }

        /// <summary>The contact impulse (<c>collision.impulse</c>), in N·s.</summary>
        public Vector3 Impulse { get; }

        /// <summary>False when Unity reported no contact point; then <see cref="Point"/> and <see cref="Normal"/> are default.</summary>
        public bool HasContactPoint { get; }

        /// <summary>True when the other side has no body or a kinematic one (static obstacle).</summary>
        public bool IsStaticCounterpart { get; }

        /// <summary>
        /// Clamp01(dot(vehicle forward, impact direction)) at the instant of the contact, where the direction is the
        /// normalized relative velocity (or the vehicle forward when it is ~0). Same formula the impact controller
        /// used, so consumers do not depend on the vehicle pose after the callback.
        /// </summary>
        public float ForwardAlignment { get; }
    }

    public readonly struct VehicleImpactEvent
    {
        public VehicleImpactEvent(MidgardDriveVehicle vehicle, Collision collision, float relativeSpeed)
        {
            Vehicle = vehicle;
            Collision = collision;
            RelativeSpeed = relativeSpeed;
            Contact = default;
        }

        // The same contact the chassis publishes on ContactChanged (Phase Enter), carried by value so ImpactDetected
        // subscribers (the Combat impact controller) stop reading the reused Collision while keeping their place in the
        // invocation order.
        public VehicleImpactEvent(MidgardDriveVehicle vehicle, Collision collision, float relativeSpeed, VehicleContactEvent contact)
        {
            Vehicle = vehicle;
            Collision = collision;
            RelativeSpeed = relativeSpeed;
            Contact = contact;
        }

        public MidgardDriveVehicle Vehicle { get; }
        public Collision Collision { get; }
        public float RelativeSpeed { get; }

        /// <summary>The contact as facts by value; default (Vehicle null) when the event was built without one.</summary>
        public VehicleContactEvent Contact { get; }
    }
}
