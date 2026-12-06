using UnityEditor;
using static LaFinca.Vehicles.Editor.FieldTier;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// Field census of the Vehicle Core: every serialized field of every Core component and asset, with its tier,
    /// section, label and tooltip. The committed census table is generated from this class.
    /// </summary>
    internal sealed class CoreFieldCensus : FieldCensusProvider
    {
        internal static bool ProfileOn(SerializedObject motor) =>
            motor.FindProperty("suspensionProfileEnabled")?.boolValue ?? false;

        /// <summary>
        /// A Core slot that names an extension asset (the drift profile, the surface profile) is shown only when an
        /// installed package declares a concrete type for it, i.e. with PRO. LITE alone hides it.
        /// </summary>
        internal static bool HasConcreteType<T>(SerializedObject _) => ExtensionTypes.HasConcrete<T>();

        public override void Register(FieldCensusBuilder builder)
        {
            builder.For<MidgardDriveVehicle>("Midgard Drive Vehicle")
                .Add("definition", Beginner, "Vehicle", "Vehicle Definition",
                    "Asset with this vehicle's mass, top speed, acceleration, braking and steering speed. Required.")
                .Add("visualRoot", Advanced, "References", "Visual Root",
                    "Transform that holds the body mesh. Effects and add-ons attach here. Empty = this GameObject.")
                .Add("mounts", Advanced, "Mount Points", "Mount Points",
                    "Named sockets add-ons attach to (weapons, accessories). Add-ons look them up by Mount Id.");

            AddIdentity(builder.For<VehicleDefinition>("Vehicle Definition"), Normal)
                .Add("mass", Beginner, "Physics", "Mass (kg)",
                    "Mass of the whole vehicle in kilograms. The motor writes it to the Rigidbody. A typical car weighs 1200-1800 kg.")
                .Add("maxSpeed", Beginner, "Drive", "Top Speed (m/s)",
                    "Speed above which the motor stops adding torque, in metres per second (10 m/s = 36 km/h).")
                .Add("acceleration", Beginner, "Drive", "Acceleration",
                    "Drive strength. Wheel torque = Acceleration x the motor's Torque Factor, in N·m.")
                .Add("braking", Beginner, "Brakes", "Braking",
                    "Brake strength. Brake torque = Braking x the motor's Brake Torque Factor, in N·m. Also used to estimate stopping distance.")
                .Add("turnSpeed", Normal, "Steering", "Steering Speed (°/s)",
                    "How fast the wheels turn toward the steering target, in degrees per second. The motor uses the larger of this and its Steer Angle Response.")
                .Add("driftProfile", Normal, "Handling", "Drift Profile",
                    "Handbrake drift tuning asset (PRO). Empty = a simple rear grip reduction tuned on the motor.",
                    HasConcreteType<VehicleDriftProfileAsset>)
                .Add("showDebug", Debug, "Debug", "Show Debug",
                    "Log setup warnings for vehicles that use this definition to the Console.")
                .Add("driftFactor", Deprecated, "Deprecated", "Arcade Drift Factor (0-1)",
                    "Read only by the simple arcade motor. The Wheel Collider Vehicle Motor ignores it; use a Drift Profile instead.");

            builder.For<WheelColliderVehicleMotor>("Wheel Collider Vehicle Motor")
                .Container("frontAxleSuspension")
                .Container("rearAxleSuspension")
                .Add("body", FieldTier.Internal, "References", "Rigidbody", "Found on this GameObject.")
                .Add("chassisCollider", FieldTier.Internal, "References", "Chassis Collider", "Found on this GameObject.")
                .Add("combatVehicle", FieldTier.Internal, "References", "Midgard Drive Vehicle", "Found on this GameObject.")
                .Add("wheels", FieldTier.Internal, "References", "Wheels", "Every Vehicle Wheel Binding under this GameObject.")
                .Add("reverseSpeedFactor", Advanced, "Drive", "Reverse Speed (x)",
                    "Top speed in reverse, as a share of the definition's Top Speed.")
                .Add("motorTorqueFactor", Advanced, "Drive", "Torque Factor (N·m)",
                    "Wheel torque per unit of the definition's Acceleration. The default suits a 1800 kg car.")
                .Add("brakeTorqueFactor", Advanced, "Brakes", "Brake Torque Factor (N·m)",
                    "Brake torque per unit of the definition's Braking.")
                .Add("idleBrakeTorque", Advanced, "Brakes", "Idle Brake Torque (N·m)",
                    "Brake torque applied with no throttle and no brake, so a released car rolls to a stop.")
                .Add("extraDownforce", Advanced, "Stability", "Extra Downforce (m/s²)",
                    "Downward acceleration added while grounded, in m/s², scaled from 0 at rest to full at Top Speed.")
                .Add("traversableDownforceMultiplier", Advanced, "Surfaces", "Downforce on Traversable (x)",
                    "Extra Downforce multiplier on Traversable surfaces (bumps, kerbs).")
                .Add("launchableDownforceMultiplier", Advanced, "Surfaces", "Downforce on Launchable (x)",
                    "Extra Downforce multiplier on Launchable surfaces (ramps). Low values let the car take off.")
                .Add("softBlockerDownforceMultiplier", Advanced, "Surfaces", "Downforce on Soft Blocker (x)",
                    "Extra Downforce multiplier on Soft Blocker surfaces.")
                .Add("launchAssistMinSpeed", Advanced, "Ramps and Climbing", "Launch Assist Min Speed (m/s)",
                    "Minimum speed, in metres per second, for the launch assist on Launchable surfaces.")
                .Add("launchAssistVelocityBoost", Advanced, "Ramps and Climbing", "Launch Assist Boost (m/s)",
                    "Speed added along the ramp when the launch assist triggers, in metres per second.")
                .Add("traversableClimbAssistSpeed", Advanced, "Ramps and Climbing", "Traversable Climb Speed (m/s)",
                    "Below this speed, in metres per second, drive torque is boosted on Traversable surfaces.")
                .Add("traversableClimbTorqueMultiplier", Advanced, "Ramps and Climbing", "Traversable Climb Torque (x)",
                    "Drive torque multiplier while climbing a Traversable surface slowly.")
                .Add("launchableClimbAssistSpeed", Advanced, "Ramps and Climbing", "Launchable Climb Speed (m/s)",
                    "Below this speed, in metres per second, drive torque is boosted on Launchable surfaces.")
                .Add("launchableClimbTorqueMultiplier", Advanced, "Ramps and Climbing", "Launchable Climb Torque (x)",
                    "Drive torque multiplier while climbing a Launchable surface slowly.")
                .Add("maxSteerAngleAtLowSpeed", Beginner, "Steering", "Steer Angle at Low Speed (°)",
                    "Largest wheel angle when the vehicle is slow, in degrees.")
                .Add("maxSteerAngleAtHighSpeed", Beginner, "Steering", "Steer Angle at Top Speed (°)",
                    "Largest wheel angle at Top Speed, in degrees. Keep it at or below the low-speed angle for stability.")
                .Add("steerAngleResponse", Advanced, "Steering", "Steer Angle Response (°/s)",
                    "Minimum rate, in degrees per second, at which the wheels turn toward the target. The definition's Steering Speed can raise it.")
                .Add("steerSpeedCurve", Advanced, "Steering", "Steer Limit Curve",
                    "Shape of the steering limit between the low-speed and top-speed angles. 1 = straight line; 2 = falls with the square of the remaining speed, keeping the front tyres near their grip peak.")
                .Add("centerOfMass", Normal, "Physics", "Center of Mass (m)",
                    "Center of mass in the chassis' local space, in metres. Lower = harder to tip over. The motor writes it to the Rigidbody.")
                .Add("chassisSurfaceFriction", Advanced, "Physics", "Chassis Friction (0-1)",
                    "Friction of the low-friction material the motor gives the chassis collider, so the body slides off walls.")
                .Add("angularDrag", Advanced, "Physics", "Angular Drag",
                    "Rotational damping the motor writes to the Rigidbody.")
                .Add("userAuthoredRigidbody", Advanced, "Physics", "Keep Rigidbody Settings",
                    "Rigidbody and collider settings the motor leaves as you set them. Nothing: the motor applies its defaults (drag 0, Interpolate, Continuous Dynamic, low-friction chassis material).")
                .Add("suspensionProfileEnabled", Normal, "Suspension", "Use Axle Profiles",
                    "On: each axle's spring and damper are derived from a ride frequency and a damping ratio, so the ride stays the same when the mass changes. Off: each wheel uses its own spring and damper.")
                .Add("frontAxleMassShare", Advanced, "Suspension", "Front Mass Share (0-1)",
                    "Share of the vehicle's mass carried by the front axle, used to derive the axle springs.", ProfileOn)
                .Add("frontAxleSuspension.frequencyHz", Normal, "Suspension", "Front Frequency (Hz)",
                    "Front ride frequency in hertz. Higher = stiffer. Most cars sit between 1 and 2 Hz.", ProfileOn)
                .Add("frontAxleSuspension.dampingRatio", Normal, "Suspension", "Front Damping Ratio",
                    "Front damping as a share of critical damping (1 = no bounce). 0.3-0.5 suits most cars.", ProfileOn)
                .Add("frontAxleSuspension.travelDistance", Advanced, "Suspension", "Front Travel (m)",
                    "Front suspension travel, in metres.", ProfileOn)
                .Add("frontAxleSuspension.targetPosition", Advanced, "Suspension", "Front Rest Position (0-1)",
                    "Where the front wheels rest along their travel: 0 = fully extended, 1 = fully compressed.", ProfileOn)
                .Add("frontAxleSuspension.forceAppPointDistance", Advanced, "Suspension", "Front Force Point (m)",
                    "Distance below the wheel centre where the front suspension pushes, in metres. Higher values reduce body roll. 0 = WheelCollider default.", ProfileOn)
                .Add("frontAxleSuspension.wheelDampingRate", Advanced, "Suspension", "Front Wheel Damping",
                    "Rotational damping of the front wheels.", ProfileOn)
                .Add("rearAxleSuspension.frequencyHz", Normal, "Suspension", "Rear Frequency (Hz)",
                    "Rear ride frequency in hertz. Higher = stiffer. Most cars sit between 1 and 2 Hz.", ProfileOn)
                .Add("rearAxleSuspension.dampingRatio", Normal, "Suspension", "Rear Damping Ratio",
                    "Rear damping as a share of critical damping (1 = no bounce). 0.3-0.5 suits most cars.", ProfileOn)
                .Add("rearAxleSuspension.travelDistance", Advanced, "Suspension", "Rear Travel (m)",
                    "Rear suspension travel, in metres.", ProfileOn)
                .Add("rearAxleSuspension.targetPosition", Advanced, "Suspension", "Rear Rest Position (0-1)",
                    "Where the rear wheels rest along their travel: 0 = fully extended, 1 = fully compressed.", ProfileOn)
                .Add("rearAxleSuspension.forceAppPointDistance", Advanced, "Suspension", "Rear Force Point (m)",
                    "Distance below the wheel centre where the rear suspension pushes, in metres. Higher values reduce body roll. 0 = WheelCollider default.", ProfileOn)
                .Add("rearAxleSuspension.wheelDampingRate", Advanced, "Suspension", "Rear Wheel Damping",
                    "Rotational damping of the rear wheels.", ProfileOn)
                .Add("antiRollStiffness", Normal, "Handling", "Anti-Roll Stiffness (N/m)",
                    "Anti-roll bar stiffness per axle, in newtons per metre of travel difference between the left and right wheels. 0 = off. Raise it if the car tips in corners.")
                .Add("recoverMaxSpeed", Advanced, "Recovery", "Recover Max Speed (m/s)",
                    "The recover action only works below this speed, in metres per second.")
                .Add("recoverUprightDotThreshold", Advanced, "Recovery", "Upright Threshold (-1 to 1)",
                    "A vehicle whose up axis points less upward than this (dot product with world up) counts as flipped.")
                .Add("recoverLiftHeight", Advanced, "Recovery", "Lift Height (m)",
                    "How high the vehicle is lifted while it is put back on its wheels, in metres.")
                .Add("recoverTransitionDuration", Advanced, "Recovery", "Recover Time (s)",
                    "Duration of the recover motion, in seconds.")
                .Add("showWheelDebug", Debug, "Debug", "Show Wheel Debug",
                    "Draw wheel contact and force lines in the Scene view while playing.")
                .Add("driftGripFloor", Advanced, "Handling", "Rear Grip on Handbrake (0-1)",
                    "Rear lateral grip at full handbrake, used when the definition has no Drift Profile.")
                .Add("driftGripRecoveryTau", Advanced, "Handling", "Handbrake Grip Recovery (s)",
                    "Time constant regaining rear grip after the handbrake, in seconds. Used when there is no Drift Profile.")
                .Add("handbrakeBrakeScale", Advanced, "Handling", "Handbrake Brake Share",
                    "Rear brake torque while the handbrake is held, as a share of Braking. Used when there is no Drift Profile.")
                .Add("handbrakeFrontBrakeShare", Advanced, "Handling", "Handbrake Front Brake (0-1)",
                    "Front brake torque while the handbrake is held without throttle or brake, as a share of Braking. 0 = the front rolls free.")
                .Add("throttleWhileBraking", Advanced, "Handling", "Left-Foot Braking",
                    "Keep the throttle's drive while the brake is held going forward. Off = braking cuts the throttle.")
                .Add("antiRollFrontShare", Advanced, "Handling", "Anti-Roll Front Share (0-1)",
                    "Share of the anti-roll stiffness on the front axle. 0.5 = both axles at Anti-Roll Stiffness; over = understeer, under = oversteer.");

            builder.For<VehicleWheelBinding>("Vehicle Wheel Binding")
                .Add("wheelCollider", FieldTier.Internal, "References", "Wheel Collider", "The WheelCollider on this GameObject.")
                .Add("canDrive", Beginner, "Role", "Drive", "This wheel receives drive torque.")
                .Add("canSteer", Beginner, "Role", "Steer",
                    "This wheel turns with the steering. A rear wheel that steers turns the opposite way (four-wheel steering).")
                .Add("canBrake", Normal, "Role", "Brake", "This wheel receives brake torque.")
                .Add("contributesGrounding", Advanced, "Role", "Counts for Grounding",
                    "This wheel counts when deciding whether the vehicle is on the ground.")
                .Add("axle", Advanced, "Role", "Axle",
                    "Front or rear axle. Auto: decided by position (in front of the chassis pivot = front axle).")
                .Add("radius", Normal, "Wheel", "Radius (m)", "Wheel radius, in metres.")
                .Add("wheelMass", Advanced, "Wheel", "Wheel Mass (kg)", "Mass of the wheel, in kilograms.")
                .Add("suspensionSpring", Normal, "Suspension", "Spring (N/m)",
                    "Spring rate, in newtons per metre. Replaced by the derived value while the motor's axle profiles are on.")
                .Add("suspensionDamper", Normal, "Suspension", "Damper (N·s/m)",
                    "Damper rate, in newton-seconds per metre. Replaced by the derived value while the motor's axle profiles are on.")
                .Add("suspensionDistance", Advanced, "Suspension", "Travel (m)", "Suspension travel, in metres.")
                .Add("suspensionTargetPosition", Advanced, "Suspension", "Rest Position (0-1)",
                    "Where the wheel rests along its travel: 0 = fully extended, 1 = fully compressed.")
                .Add("suspensionForceAppPointDistance", Advanced, "Suspension", "Force Point (m)",
                    "Distance below the wheel centre where the suspension pushes, in metres. 0 = WheelCollider default.")
                .Add("suspensionWheelDampingRate", Advanced, "Suspension", "Wheel Damping", "Rotational damping of the wheel.")
                .Add("forwardFrictionStiffness", Advanced, "Tyre Grip", "Forward Grip (x)",
                    "Grip multiplier along the wheel's rolling direction (acceleration and braking).")
                .Add("sidewaysFrictionStiffness", Advanced, "Tyre Grip", "Sideways Grip (x)",
                    "Grip multiplier across the wheel (cornering).")
                .Add("sidewaysExtremumSlip", Advanced, "Tyre Curve", "Peak Grip Slip",
                    "Sideways slip at peak grip. Must be below Sliding Slip.")
                .Add("sidewaysExtremumValue", Advanced, "Tyre Curve", "Peak Grip", "Sideways grip at the peak.")
                .Add("sidewaysAsymptoteSlip", Advanced, "Tyre Curve", "Sliding Slip",
                    "Sideways slip at which the tyre settles into its sliding grip. Must be above Peak Grip Slip.")
                .Add("sidewaysAsymptoteValue", Advanced, "Tyre Curve", "Sliding Grip", "Sideways grip once sliding.")
                .Add("wheelVisual", Normal, "Visual", "Wheel Visual",
                    "Transform of the wheel mesh, moved and spun to match the WheelCollider. Empty = the wheel does not visibly turn.")
                .Add("visualRotationOffset", Advanced, "Visual", "Visual Rotation Offset (°)",
                    "Rotation applied to the wheel visual, in degrees, so the mesh axle lines up with the WheelCollider.")
                .Add("syncWheelVisual", Advanced, "Visual", "Sync Visual", "Move and spin the wheel visual every frame.");

            builder.For<VehicleMountPoint>("Vehicle Mount Point")
                .Add("mountId", Beginner, "Mount", "Mount Id",
                    "Name add-ons use to find this mount point, for example Front or Top.")
                .Add("attachPoint", Normal, "Mount", "Attach Point",
                    "Transform the add-on is attached to. Empty = this transform.");

            builder.For<VehicleSurfaceAuthoring>("Vehicle Surface")
                .Add("category", Beginner, "Surface", "Category",
                    "How vehicles treat this ground: drivable, a ramp, an obstacle, a hazard.")
                .Add("surfaceProfile", Normal, "Surface", "Surface Profile",
                    "Grip and speed multipliers for vehicles on this ground (PRO). Empty = asphalt values.",
                    HasConcreteType<VehicleSurfaceProfileAsset>);

            builder.For<SlopeThresholdDefinition>("Slope Thresholds")
                .Add("contactFilterNormalY", Normal, "Thresholds", "Ground Contact Normal Y (0-1)",
                    "Contacts whose normal points less upward than this are not ground.")
                .Add("wallBoundaryNormalY", Normal, "Thresholds", "Wall Normal Y (0-1)",
                    "Contacts whose normal points less upward than this are walls.")
                .Add("landingNormalY", Normal, "Thresholds", "Landing Normal Y (0-1)",
                    "Normal Y above which an unmarked surface counts as a landing surface.")
                .Add("hysteresisMargin", Advanced, "Thresholds", "Hysteresis",
                    "Margin applied on both sides of each threshold so a normal near a boundary does not flicker.");
        }

        internal static TypeCensus AddIdentity(TypeCensus census, FieldTier tier) =>
            census
                .Add("id", tier, "Identity", "Id",
                    "Stable lowercase identifier: segments of a-z, 0-9 and _ separated by dots, for example vehicle.sedan.")
                .Add("displayName", tier, "Identity", "Display Name", "Name shown to players.");
    }
}
