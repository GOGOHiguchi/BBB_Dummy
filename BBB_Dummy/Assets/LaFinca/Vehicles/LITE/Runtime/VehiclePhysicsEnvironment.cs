using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace LaFinca.Vehicles
{
    /// <summary>
    /// The physics environment the product was tuned in, and the checks that compare a project against it. The product
    /// never writes Project Settings: timestep-dependent math derives from <see cref="Time.fixedDeltaTime"/>, and a
    /// different gravity or solver setup is reported as a Warning, because the tuning constants were fitted at the
    /// reference values.
    /// </summary>
    public static class VehiclePhysicsEnvironment
    {
        internal const float ReferenceFixedDeltaTime = 0.02f;
        internal const float ReferenceGravityMagnitude = 9.81f;
        internal const int ReferenceSolverIterations = 6;
        internal const int ReferenceSolverVelocityIterations = 1;

        /// <summary>
        /// Ride-frequency ceiling at the reference timestep (above it the spring starts to explode). The ceiling is a
        /// fixed fraction of the physics rate, so <see cref="MaxStableSuspensionFrequencyHz(float)"/> scales it.
        /// </summary>
        internal const float ReferenceMaxStableSuspensionFrequencyHz = 3f;

        private const float GravityMagnitudeTolerance = 0.01f;
        private const float GravityDirectionTolerance = 0.999f;
        private const float TimestepTolerance = 1e-6f;

        /// <summary>
        /// Stability ceiling of the ride frequency for a timestep: <c>3 Hz × (0.02 s / dt)</c>, i.e. the same frequency
        /// × timestep product the reference ceiling has. Exactly 3 Hz at 0.02 s; 6 Hz at 0.01 s.
        /// </summary>
        public static float MaxStableSuspensionFrequencyHz(float fixedDeltaTime)
        {
            if (fixedDeltaTime <= 0f) return ReferenceMaxStableSuspensionFrequencyHz;
            return ReferenceMaxStableSuspensionFrequencyHz * (ReferenceFixedDeltaTime / fixedDeltaTime);
        }

        public static float CurrentMaxStableSuspensionFrequencyHz =>
            MaxStableSuspensionFrequencyHz(Time.fixedDeltaTime);

        /// <summary>Compares an environment with the reference and appends what differs. Never changes anything.</summary>
        internal static void Evaluate(float fixedDeltaTime, Vector3 gravity, int solverIterations,
            int solverVelocityIterations, List<VehiclePhysicsIssue> issues, Object context = null)
        {
            if (issues == null) return;

            if (Mathf.Abs(fixedDeltaTime - ReferenceFixedDeltaTime) > TimestepTolerance)
            {
                issues.Add(new VehiclePhysicsIssue(
                    VehiclePhysicsIssueCode.FixedTimestepDiffersFromReference, VehiclePhysicsIssueSeverity.Info,
                    string.Format(CultureInfo.InvariantCulture,
                        "Fixed timestep is {0:0.####} s; the vehicle was tuned at {1:0.##} s. Rates, drift and suspension " +
                        "limits are derived from the timestep (suspension ceiling now {2:0.##} Hz).",
                        fixedDeltaTime, ReferenceFixedDeltaTime, MaxStableSuspensionFrequencyHz(fixedDeltaTime)),
                    context));
            }

            float magnitude = gravity.magnitude;
            bool pointsDown = magnitude > 0f && Vector3.Dot(gravity / magnitude, Vector3.down) >= GravityDirectionTolerance;
            if (Mathf.Abs(magnitude - ReferenceGravityMagnitude) > GravityMagnitudeTolerance || !pointsDown)
            {
                issues.Add(new VehiclePhysicsIssue(
                    VehiclePhysicsIssueCode.GravityDiffersFromReference, VehiclePhysicsIssueSeverity.Warning,
                    string.Format(CultureInfo.InvariantCulture,
                        "Gravity is ({0:0.##}, {1:0.##}, {2:0.##}); the vehicle tuning was fitted at (0, -{3:0.##}, 0). " +
                        "Handling will differ from the authored values. Project Settings are not changed.",
                        gravity.x, gravity.y, gravity.z, ReferenceGravityMagnitude),
                    context));
            }

            if (solverIterations != ReferenceSolverIterations
                || solverVelocityIterations != ReferenceSolverVelocityIterations)
            {
                issues.Add(new VehiclePhysicsIssue(
                    VehiclePhysicsIssueCode.SolverIterationsDifferFromReference, VehiclePhysicsIssueSeverity.Warning,
                    string.Format(CultureInfo.InvariantCulture,
                        "Default solver iterations are {0}/{1}; the vehicle was tuned at {2}/{3}. Contacts and joints " +
                        "may resolve differently. Project Settings are not changed.",
                        solverIterations, solverVelocityIterations,
                        ReferenceSolverIterations, ReferenceSolverVelocityIterations),
                    context));
            }
        }

        /// <summary><see cref="Evaluate"/> over the running project's Time and Physics settings.</summary>
        public static void EvaluateCurrent(List<VehiclePhysicsIssue> issues, Object context = null) =>
            Evaluate(Time.fixedDeltaTime, Physics.gravity, Physics.defaultSolverIterations,
                Physics.defaultSolverVelocityIterations, issues, context);
    }
}
