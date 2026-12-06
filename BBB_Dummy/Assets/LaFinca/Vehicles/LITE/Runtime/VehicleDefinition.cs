using UnityEngine;

namespace LaFinca.Vehicles
{
    // The physical model of a vehicle only.
    [CreateAssetMenu(menuName = "Midgard Drive/Vehicle Definition", fileName = "NewVehicleDefinition")]
    [HelpURL(VehicleDocumentationLinks.VehicleDefinition)]
    public sealed class VehicleDefinition : DefinitionAsset
    {
        [Header("Stats")]
        [SerializeField, Min(0f)]
        private float maxSpeed = 18f;

        [SerializeField, Min(0f)]
        private float mass = 1f;

        [SerializeField, Min(0f)]
        private float acceleration = 35f;

        [SerializeField, Min(0f)]
        private float braking = 50f;

        [SerializeField, Min(0f)]
        private float turnSpeed = 120f;

        // Not read by the Wheel Collider Vehicle Motor (its drift comes from a Drift Profile); kept for custom motors that
        // want a single drift value. Hidden from the Inspector.
        [SerializeField, Range(0f, 1f), HideInInspector]
        private float driftFactor = 0.25f;

        // Handbrake drift physics for this vehicle. Without PRO the slot is empty and hidden.
        [SerializeField]
        [Tooltip("Handbrake drift tuning (Midgard Drive PRO). Leave empty to keep the motor's own handbrake: a rear grip reduction tuned on the motor.")]
        private VehicleDriftProfileAsset driftProfile;

        [Header("Debug")]
        [SerializeField]
        private bool showDebug;

        public string VehicleId => Id;
        public float MaxSpeed => maxSpeed;
        public float Mass => mass;
        public float Acceleration => acceleration;
        public float Braking => braking;
        public float TurnSpeed => turnSpeed;
        public float DriftFactor => driftFactor;
        public VehicleDriftProfileAsset DriftProfile => driftProfile;
        public bool ShowDebug => showDebug;

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            maxSpeed = Mathf.Max(0f, maxSpeed);
            mass = Mathf.Max(0f, mass);
            acceleration = Mathf.Max(0f, acceleration);
            braking = Mathf.Max(0f, braking);
            turnSpeed = Mathf.Max(0f, turnSpeed);
            driftFactor = Mathf.Clamp01(driftFactor);
        }
#endif
    }
}
