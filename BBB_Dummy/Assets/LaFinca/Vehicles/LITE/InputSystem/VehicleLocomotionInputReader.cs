using UnityEngine;
using UnityEngine.InputSystem;

namespace LaFinca.Vehicles.InputSystem
{
    /// <summary>
    /// Drives a <see cref="MidgardDriveVehicle"/> from Input System actions: Accelerate, Brake, Steer and Handbrake.
    /// </summary>
    /// <remarks>
    /// The optional Input System integration of the Vehicle Core: the assembly compiles only when
    /// <c>com.unity.inputsystem</c> is in the project, and the Core never references it. The reader only turns four
    /// actions into a <see cref="VehicleMotorInput"/> and hands it to <see cref="MidgardDriveVehicle.ApplyMotorInput"/>,
    /// exactly what a script does without the Input System.
    /// <list type="bullet">
    /// <item>Actions are <see cref="InputActionReference"/> fields. There is no action-name lookup, so renaming the
    /// action map or the actions in the asset does not break anything. The package ships a default asset
    /// (<c>LaFincaVehicleDefaultActions.inputactions</c>) to point them at.</item>
    /// <item>No pause, combat or UI command lives here. Disabling this component does not stop the motor; whoever
    /// disables the vehicle owns that side effect.</item>
    /// </list>
    /// </remarks>
    [AddComponentMenu("Midgard Drive/Input System/Vehicle Locomotion Input Reader")]
    [HelpURL(VehicleDocumentationLinks.InputSystemIntegration)]
    [DefaultExecutionOrder(-150)]
    [DisallowMultipleComponent]
    public sealed class VehicleLocomotionInputReader : MonoBehaviour
    {
        [SerializeField, Tooltip("Vehicle to drive. Defaults to the MidgardDriveVehicle on this GameObject.")]
        private MidgardDriveVehicle chassis;

        [Header("Actions")]
        [SerializeField, Tooltip("Throttle, 0..1 (Button or Value/Axis).")]
        private InputActionReference accelerateAction;

        [SerializeField, Tooltip("Brake and reverse, 0..1 (Button or Value/Axis).")]
        private InputActionReference brakeAction;

        [SerializeField, Tooltip("Steering, -1..1 (Value/Axis).")]
        private InputActionReference steerAction;

        [SerializeField, Tooltip("Optional handbrake, 0..1 (Button or Value/Axis).")]
        private InputActionReference handbrakeAction;

        [SerializeField, Tooltip("When off, the brake action never turns into reverse throttle.")]
        private bool allowReverse = true;

        public MidgardDriveVehicle Chassis => chassis;

        /// <summary>True when the three required actions (accelerate, brake, steer) resolve to an action.</summary>
        public bool HasRequiredActions =>
            Resolve(accelerateAction) != null && Resolve(brakeAction) != null && Resolve(steerAction) != null;

        /// <summary>Assigns the actions from code (tests, samples, runtime rebinding UIs). <c>null</c> clears one.</summary>
        public void SetActions(
            InputActionReference accelerate,
            InputActionReference brake,
            InputActionReference steer,
            InputActionReference handbrake)
        {
            accelerateAction = accelerate;
            brakeAction = brake;
            steerAction = steer;
            handbrakeAction = handbrake;
            EnableActions();
        }

        public void SetChassis(MidgardDriveVehicle value)
        {
            chassis = value;
        }

        /// <summary>The command the reader would send this frame, read from the current action values.</summary>
        public VehicleMotorInput ReadMotorInput() =>
            new VehicleMotorInput(
                ReadValue(Resolve(accelerateAction)),
                ReadValue(Resolve(steerAction)),
                ReadValue(Resolve(brakeAction)),
                allowReverse,
                ReadValue(Resolve(handbrakeAction)));

        private void Reset()
        {
            chassis = GetComponent<MidgardDriveVehicle>();
        }

        private void Awake()
        {
            if (chassis == null)
            {
                chassis = GetComponent<MidgardDriveVehicle>();
            }

            if (chassis == null)
            {
                Debug.LogError($"{nameof(VehicleLocomotionInputReader)} needs a {nameof(MidgardDriveVehicle)} to drive.", this);
                enabled = false;
                return;
            }

            if (!HasRequiredActions)
            {
                Debug.LogError(
                    $"{nameof(VehicleLocomotionInputReader)} needs the Accelerate, Brake and Steer actions. Assign them " +
                    "(for example from LaFincaVehicleDefaultActions).", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            EnableActions();
        }

        private void Update()
        {
            if (chassis == null)
            {
                return;
            }

            EnableActions();
            chassis.ApplyMotorInput(ReadMotorInput());
        }

        private void EnableActions()
        {
            Resolve(accelerateAction)?.Enable();
            Resolve(brakeAction)?.Enable();
            Resolve(steerAction)?.Enable();
            Resolve(handbrakeAction)?.Enable();
        }

        private static InputAction Resolve(InputActionReference reference) => reference != null ? reference.action : null;

        private static float ReadValue(InputAction action)
        {
            if (action == null)
            {
                return 0f;
            }

            return action.type == InputActionType.Button
                ? (action.IsPressed() ? 1f : 0f)
                : action.ReadValue<float>();
        }
    }
}
