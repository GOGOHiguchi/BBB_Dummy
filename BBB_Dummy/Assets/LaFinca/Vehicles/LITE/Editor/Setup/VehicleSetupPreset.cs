using UnityEngine;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// A calibrated starting point for <see cref="VehicleSetup"/>: a Vehicle Definition plus the drivetrain, motor,
    /// wheel and body values the Setup Vehicle wizard writes. Setup copies the definition for each new vehicle; the
    /// preset itself is never edited in place. Editor-only data: nothing here ships in a player build.
    /// </summary>
    [CreateAssetMenu(menuName = "Midgard Drive/Vehicle Setup Preset", fileName = "NewVehicleSetupPreset", order = 40)]
    [HelpURL(VehicleDocumentationLinks.BaseUrl + "setup/presets")]
    public sealed class VehicleSetupPreset : ScriptableObject
    {
        [SerializeField, Tooltip("Name shown in the Setup Vehicle window.")]
        private string displayName = "Preset";

        [SerializeField, Tooltip("Position in the Setup Vehicle list; the lowest is the default choice.")]
        private int order;

        [SerializeField, TextArea(2, 4), Tooltip("One or two sentences describing how a vehicle made from this preset drives.")]
        private string summary;

        [SerializeField, Tooltip("Template Vehicle Definition. Setup copies it next to your project assets; this one is never changed.")]
        private VehicleDefinition definition;

        [Header("Drivetrain")]
        [SerializeField, Tooltip("Which axle the engine drives.")]
        private VehicleDriveLayout drive = VehicleDriveLayout.RearWheelDrive;

        [Header("Body (used when the vehicle has no model)")]
        [SerializeField, Tooltip("Size of the chassis box collider and placeholder body, in meters (width, height, length).")]
        private Vector3 bodySize = new Vector3(1.75f, 0.55f, 4.3f);

        [SerializeField, Min(0f), Tooltip("Height of the chassis box above the ground, in meters.")]
        private float groundClearance = 0.3f;

        [SerializeField, Min(0.1f), Tooltip("Distance between the left and right wheel centers, in meters.")]
        private float track = 1.55f;

        [SerializeField, Min(0.1f), Tooltip("Distance between the front and rear axles, in meters.")]
        private float wheelbase = 2.6f;

        [SerializeField, Tooltip("Center of mass height above the wheel centers, in meters.")]
        private float centerOfMassAboveAxle = 0.1f;

        [Header("Motor")]
        [SerializeField, Min(0.1f), Tooltip("Engine torque per unit of Definition Acceleration (N·m).")]
        private float motorTorqueFactor = 120f;

        [SerializeField, Min(0.1f), Tooltip("Brake torque per unit of Definition Braking (N·m).")]
        private float brakeTorqueFactor = 50f;

        [SerializeField, Min(0f), Tooltip("Maximum steering angle when slow, in degrees.")]
        private float maxSteerAngleAtLowSpeed = 32f;

        [SerializeField, Min(0f), Tooltip("Maximum steering angle at top speed, in degrees.")]
        private float maxSteerAngleAtHighSpeed = 12f;

        [SerializeField, Min(0f), Tooltip("How fast the wheels turn toward the requested angle, in degrees per second.")]
        private float steerAngleResponse = 150f;

        [SerializeField, Min(0f), Tooltip("Rotational damping of the body (Rigidbody angular drag).")]
        private float angularDrag = 0.5f;

        [SerializeField, Min(0f), Tooltip("Anti-roll bar stiffness per axle, in N/m. Higher keeps the body flatter in corners.")]
        private float antiRollStiffness = 6000f;

        [SerializeField, Min(0f), Tooltip("Extra downforce, multiplied by the speed, in N per m/s.")]
        private float extraDownforce = 2f;

        [SerializeField, Range(0f, 1f), Tooltip("Lowest rear grip while the handbrake is held (0..1).")]
        private float driftGripFloor = 0.35f;

        // The steering limit's shape and the handbrake's brake shares travel with the preset.
        [SerializeField, Min(0.1f), Tooltip("Shape of the steering limit between the slow and top-speed angles. 1 = straight line; 2 = falls with the square of the remaining speed.")]
        private float steerSpeedCurve = 1f;

        [SerializeField, Min(0f), Tooltip("Rear brake torque while the handbrake is held, as a share of Braking (when the definition has no Drift Profile).")]
        private float handbrakeBrakeScale = 0.4f;

        [SerializeField, Range(0f, 1f), Tooltip("Front brake torque while the handbrake is held without throttle or brake, as a share of Braking.")]
        private float handbrakeFrontBrakeShare = 0f;

        [Header("Suspension (per axle)")]
        [SerializeField, Range(0f, 1f), Tooltip("Share of the mass carried by the front axle.")]
        private float frontAxleMassShare = 0.55f;

        [SerializeField, Tooltip("Front axle spring frequency (Hz), damping ratio, travel (m) and rest position.")]
        private AxleSuspensionProfile frontAxleSuspension = AxleSuspensionProfile.Default;

        [SerializeField, Tooltip("Rear axle spring frequency (Hz), damping ratio, travel (m) and rest position.")]
        private AxleSuspensionProfile rearAxleSuspension = AxleSuspensionProfile.Default;

        [Header("Wheels")]
        [SerializeField, Min(0.05f), Tooltip("Wheel radius when the vehicle has no wheel model, in meters.")]
        private float wheelRadius = 0.34f;

        [SerializeField, Min(0.05f), Tooltip("Wheel width of the placeholder wheels, in meters.")]
        private float wheelWidth = 0.25f;

        [SerializeField, Min(0.01f), Tooltip("Mass of each wheel, in kg.")]
        private float wheelMass = 20f;

        [SerializeField, Min(0.01f), Tooltip("Tyre grip along the rolling direction (traction and braking).")]
        private float forwardFrictionStiffness = 1.1f;

        [SerializeField, Min(0.01f), Tooltip("Tyre grip sideways (cornering).")]
        private float sidewaysFrictionStiffness = 1.35f;

        // With the same sideways grip on both axles, a lift in a fast corner moved the load forward and the light rear
        // broke away (hatch up to 38° of slide).
        [SerializeField, Min(0.1f), Tooltip("Rear tyres' sideways grip, times Sideways Grip (over 1 = a planted rear that does not snap on a lift).")]
        private float rearSidewaysGripScale = 1f;

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
        public int Order => order;
        public string Summary => summary;
        public VehicleDefinition Definition => definition;
        public VehicleDriveLayout Drive => drive;
        public Vector3 BodySize => bodySize;
        public float GroundClearance => groundClearance;
        public float Track => track;
        public float Wheelbase => wheelbase;
        public float CenterOfMassAboveAxle => centerOfMassAboveAxle;
        public float MotorTorqueFactor => motorTorqueFactor;
        public float BrakeTorqueFactor => brakeTorqueFactor;
        public float MaxSteerAngleAtLowSpeed => maxSteerAngleAtLowSpeed;
        public float MaxSteerAngleAtHighSpeed => maxSteerAngleAtHighSpeed;
        public float SteerAngleResponse => steerAngleResponse;
        public float AngularDrag => angularDrag;
        public float AntiRollStiffness => antiRollStiffness;
        public float ExtraDownforce => extraDownforce;
        public float DriftGripFloor => driftGripFloor;
        // Internal, so the frozen v1.0 public API does not change; the wizard reads them.
        internal float SteerSpeedCurve => steerSpeedCurve;
        internal float HandbrakeBrakeScale => handbrakeBrakeScale;
        internal float HandbrakeFrontBrakeShare => handbrakeFrontBrakeShare;
        internal float RearSidewaysGripScale => rearSidewaysGripScale;
        public float FrontAxleMassShare => frontAxleMassShare;
        public AxleSuspensionProfile FrontAxleSuspension => frontAxleSuspension;
        public AxleSuspensionProfile RearAxleSuspension => rearAxleSuspension;
        public float WheelRadius => wheelRadius;
        public float WheelWidth => wheelWidth;
        public float WheelMass => wheelMass;
        public float ForwardFrictionStiffness => forwardFrictionStiffness;
        public float SidewaysFrictionStiffness => sidewaysFrictionStiffness;
    }
}
