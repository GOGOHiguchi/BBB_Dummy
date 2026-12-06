using UnityEngine;

namespace LaFinca.Vehicles
{
    // The explicit axle of a wheel, separate from whether it steers. Authored on VehicleWheelBinding. That is the
    // convention the suspension mass share and the anti-roll pairing already used, so Auto keeps every existing
    // vehicle's axles. A resolved axle is always Front or Rear, never Auto. Values are explicit and only ever appended.
    public enum VehicleAxle
    {
        Auto = 0,
        Front = 1,
        Rear = 2,
    }

    // The drivetrain the wheels declare, derived from each wheel's axle and its canDrive flag.
    public enum VehicleDriveLayout
    {
        None = 0,
        FrontWheelDrive = 1,
        RearWheelDrive = 2,
        AllWheelDrive = 3,
    }

    // The steering the wheels declare, derived from each wheel's axle and its canSteer flag.
    public enum VehicleSteeringLayout
    {
        None = 0,
        FrontSteering = 1,
        RearSteering = 2,
        AllWheelSteering = 3,
    }

    /// <summary>
    /// The single source every axle-dependent subsystem of the motor reads — torque and handbrake dispatch, drift grip,
    /// steering phase, suspension mass share and the anti-roll pairing. Pure, so the classification is pinned by
    /// EditMode tests without a scene.
    /// </summary>
    internal static class VehicleAxleModel
    {
        /// <summary>Auto wheels closer than this (metres) to the chassis centre plane are reported as ambiguous.</summary>
        public const float CenterPlaneTolerance = 0.01f;

        /// <summary>An authored Front or Rear wins; anything else (Auto) resolves by position, front at z &gt;= 0.</summary>
        public static VehicleAxle Resolve(VehicleAxle authored, float localZ)
        {
            switch (authored)
            {
                case VehicleAxle.Front:
                    return VehicleAxle.Front;
                case VehicleAxle.Rear:
                    return VehicleAxle.Rear;
                case VehicleAxle.Auto:
                    return ResolveByPosition(localZ);
                default:
                    return ResolveByPosition(localZ);
            }
        }

        public static VehicleAxle ResolveByPosition(float localZ) =>
            localZ >= 0f ? VehicleAxle.Front : VehicleAxle.Rear;

        /// <summary>An Auto wheel sitting on the centre plane: its axle is a coin toss of the pivot, so it is flagged.</summary>
        public static bool IsPositionAmbiguous(VehicleAxle authored, float localZ) =>
            authored != VehicleAxle.Front && authored != VehicleAxle.Rear
            && Mathf.Abs(localZ) < CenterPlaneTolerance;

        /// <summary>An authored axle on the other side of the centre plane (allowed, but reported).</summary>
        public static bool DisagreesWithPosition(VehicleAxle authored, float localZ)
        {
            if (authored != VehicleAxle.Front && authored != VehicleAxle.Rear) return false;
            if (Mathf.Abs(localZ) < CenterPlaneTolerance) return false;
            return ResolveByPosition(localZ) != authored;
        }

        /// <summary>
        /// Steering phase of an axle: the front follows the steer command, the rear turns against it. A rear-steered
        /// vehicle then yaws the way the command asks, and a 4-wheel-steered one turns tighter (counter-phase).
        /// </summary>
        public static float SteerPhase(VehicleAxle resolved)
        {
            switch (resolved)
            {
                case VehicleAxle.Rear:
                    return -1f;
                case VehicleAxle.Front:
                    return 1f;
                case VehicleAxle.Auto:
                    return 1f;
                default:
                    return 1f;
            }
        }

        public static VehicleDriveLayout ClassifyDrive(bool anyFrontWheelDrives, bool anyRearWheelDrives)
        {
            if (anyFrontWheelDrives && anyRearWheelDrives) return VehicleDriveLayout.AllWheelDrive;
            if (anyFrontWheelDrives) return VehicleDriveLayout.FrontWheelDrive;
            if (anyRearWheelDrives) return VehicleDriveLayout.RearWheelDrive;
            return VehicleDriveLayout.None;
        }

        public static VehicleSteeringLayout ClassifySteering(bool anyFrontWheelSteers, bool anyRearWheelSteers)
        {
            if (anyFrontWheelSteers && anyRearWheelSteers) return VehicleSteeringLayout.AllWheelSteering;
            if (anyFrontWheelSteers) return VehicleSteeringLayout.FrontSteering;
            if (anyRearWheelSteers) return VehicleSteeringLayout.RearSteering;
            return VehicleSteeringLayout.None;
        }
    }

    /// <summary>
    /// What a vehicle's wheels declare once every axle is resolved.
    /// </summary>
    public readonly struct VehicleAxleLayout
    {
        public VehicleAxleLayout(VehicleDriveLayout drive, VehicleSteeringLayout steering,
            int frontWheelCount, int rearWheelCount)
        {
            Drive = drive;
            Steering = steering;
            FrontWheelCount = frontWheelCount;
            RearWheelCount = rearWheelCount;
        }

        public VehicleDriveLayout Drive { get; }
        public VehicleSteeringLayout Steering { get; }
        public int FrontWheelCount { get; }
        public int RearWheelCount { get; }
    }
}
