using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// The Setup Vehicle window: pick the object, a preset and where to save the definition, then one click. Opened
    /// from Tools > Midgard Drive > Setup Vehicle, from the Midgard Drive Vehicle Inspector, or from the component's context
    /// menu.
    /// </summary>
    internal sealed class VehicleSetupWindow : EditorWindow
    {
        private GameObject _target;
        private List<VehicleSetupPreset> _presets = new List<VehicleSetupPreset>();
        private int _presetIndex;
        private string _folder = "Assets";
        private bool _addInput = true;
        private bool _placeholders = true;
        private string _message;
        private MessageType _messageType;
        private Vector2 _scroll;

        [MenuItem(VehicleProductMenu.Root + "Setup Vehicle...", priority = 10)]
        internal static void OpenFromMenu() => Open(Selection.activeGameObject);

        [MenuItem("CONTEXT/" + nameof(MidgardDriveVehicle) + "/Setup Vehicle...")]
        private static void OpenFromContext(MenuCommand command) => Open(((Component)command.context).gameObject);

        internal static VehicleSetupWindow Open(GameObject target)
        {
            var window = GetWindow<VehicleSetupWindow>(true, "Setup Vehicle", true);
            window.minSize = new Vector2(380f, 360f);
            window._target = target;
            window._message = null;
            window.RefreshPresets();
            return window;
        }

        private void OnEnable() => RefreshPresets();

        private void OnSelectionChange()
        {
            if (Selection.activeGameObject != null && !EditorUtility.IsPersistent(Selection.activeGameObject))
            {
                _target = Selection.activeGameObject;
                Repaint();
            }
        }

        private void RefreshPresets()
        {
            var current = _presets.Count > _presetIndex ? _presets[_presetIndex] : null;
            _presets = VehicleSetup.FindPresets();
            _presetIndex = current != null ? Mathf.Max(0, _presets.IndexOf(current)) : 0;
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.LabelField("Turn an empty GameObject or a vehicle model into a drivable vehicle.", EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space();

            _target = (GameObject)EditorGUILayout.ObjectField(
                new GUIContent("Vehicle", "The empty GameObject or the vehicle model in the scene."), _target, typeof(GameObject), true);

            if (_presets.Count == 0)
            {
                EditorGUILayout.HelpBox("No Vehicle Setup Preset in the project. The product ships three (Sedan, Arcade, Heavy).",
                    MessageType.Error);
            }
            else
            {
                _presetIndex = EditorGUILayout.Popup(new GUIContent("Preset", "Calibrated starting values. The preset is copied, never changed."),
                    Mathf.Clamp(_presetIndex, 0, _presets.Count - 1), _presets.Select(preset => preset.DisplayName).ToArray());
                var summary = _presets[_presetIndex].Summary;
                if (!string.IsNullOrEmpty(summary)) EditorGUILayout.LabelField(summary, EditorStyles.wordWrappedMiniLabel);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                _folder = EditorGUILayout.TextField(new GUIContent("Save Definition In", "Project folder for the new Vehicle Definition."), _folder);
                if (GUILayout.Button("...", GUILayout.Width(28f)))
                {
                    var picked = EditorUtility.OpenFolderPanel("Save Vehicle Definition In", "Assets", string.Empty);
                    var relative = ToProjectPath(picked);
                    if (relative != null) _folder = relative;
                }
            }

            using (new EditorGUI.DisabledScope(!VehicleSetup.CanAddInput))
            {
                _addInput = EditorGUILayout.Toggle(new GUIContent("Add Player Input",
                    "Adds the Vehicle Locomotion Input Reader with the default actions (keyboard and gamepad)."), _addInput && VehicleSetup.CanAddInput);
            }

            if (!VehicleSetup.CanAddInput)
            {
                EditorGUILayout.HelpBox("Player input needs the Input System package. Without it, drive the vehicle from a script.", MessageType.None);
            }

            var detected = VehicleSetup.DetectWheels(_target, out var detectNote);
            var hasModel = _target != null && _target.GetComponentsInChildren<Renderer>(true).Length > 0;
            if (!hasModel)
            {
                _placeholders = EditorGUILayout.Toggle(new GUIContent("Placeholder Model",
                    "No model on the object: build a box body and cylinder wheels so the vehicle is visible."), _placeholders);
            }

            EditorGUILayout.Space();
            var problem = VehicleSetup.CheckTarget(_target);
            if (problem != null)
            {
                EditorGUILayout.HelpBox(problem, MessageType.Info);
            }
            else if (detected.Count > 0)
            {
                EditorGUILayout.HelpBox($"Wheels found on the model: {detected.Count} " +
                                        $"({detected.Count(wheel => wheel.Axle == VehicleAxle.Front)} front, " +
                                        $"{detected.Count(wheel => wheel.Axle == VehicleAxle.Rear)} rear).", MessageType.None);
            }
            else
            {
                EditorGUILayout.HelpBox((hasModel && detectNote != null ? detectNote + " " : string.Empty) +
                                        "Four wheels will be placed from the preset's layout.", MessageType.None);
            }

            using (new EditorGUI.DisabledScope(problem != null || _presets.Count == 0))
            {
                if (GUILayout.Button("Set Up Vehicle", GUILayout.Height(28f))) Run();
            }

            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _messageType);
            EditorGUILayout.EndScrollView();
        }

        private void Run()
        {
            var result = VehicleSetup.Run(new VehicleSetupRequest
            {
                Target = _target,
                Preset = _presets[_presetIndex],
                DefinitionFolder = _folder,
                AddInput = _addInput && VehicleSetup.CanAddInput,
                CreatePlaceholderVisuals = _placeholders,
            });

            if (!result.Succeeded)
            {
                _message = result.Error;
                _messageType = MessageType.Error;
                return;
            }

            Selection.activeGameObject = result.Chassis.gameObject;
            _message = $"'{result.Chassis.name}' is ready: {result.Wheels.Count} wheels, {_presets[_presetIndex].DisplayName} preset" +
                       (result.InputAdded ? ", player input." : ".") + " Press Play to drive.\n" + string.Join("\n", result.Notes);
            _messageType = MessageType.Info;
        }

        private static string ToProjectPath(string absolute)
        {
            if (string.IsNullOrEmpty(absolute)) return null;
            var normalized = absolute.Replace('\\', '/');
            var dataPath = Application.dataPath.Replace('\\', '/');
            if (normalized == dataPath) return "Assets";
            return normalized.StartsWith(dataPath + "/") ? "Assets" + normalized.Substring(dataPath.Length) : null;
        }
    }
}
