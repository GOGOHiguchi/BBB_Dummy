using UnityEngine;

namespace LaFinca.Vehicles
{
    public readonly struct VehicleMotorInput
    {
        public VehicleMotorInput(float throttle, float steer, float brake, bool allowReverse = true)
            : this(throttle, steer, brake, allowReverse, 0f)
        {
        }

        public VehicleMotorInput(float throttle, float steer, float brake, bool allowReverse, float handbrake)
        {
            Throttle = Mathf.Clamp01(throttle);
            Steer = Mathf.Clamp(steer, -1f, 1f);
            Brake = Mathf.Clamp01(brake);
            AllowReverse = allowReverse;
            Handbrake = Mathf.Clamp01(handbrake);
        }

        public float Throttle { get; }
        public float Steer { get; }
        public float Brake { get; }
        public bool AllowReverse { get; }
        public float Handbrake { get; }
        public bool HasMovementIntent => Throttle > 0f || Brake > 0f || Mathf.Abs(Steer) > 0f || Handbrake > 0f;

        public static VehicleMotorInput Zero => new(0f, 0f, 0f);
    }
}
