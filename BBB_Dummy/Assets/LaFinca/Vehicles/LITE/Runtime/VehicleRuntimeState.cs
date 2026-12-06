using System;
using UnityEngine;

namespace LaFinca.Vehicles
{
    // Mutable match-time state for one vehicle instance. Never stored in ScriptableObject assets. motion state only.
    // Health was never serialized here, so no data migrates.
    public sealed class VehicleRuntimeState
    {
        public VehicleRuntimeState(VehicleDefinition definition)
        {
            Reset(definition);
        }

        public bool IsGrounded { get; private set; }
        public float CurrentSpeed { get; private set; }

        public void SetGrounded(bool value)
        {
            IsGrounded = value;
        }

        public void SetCurrentSpeed(float value)
        {
            CurrentSpeed = Mathf.Max(0f, value);
        }

        public void Reset(VehicleDefinition definition)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            IsGrounded = false;
            CurrentSpeed = 0f;
        }
    }
}
