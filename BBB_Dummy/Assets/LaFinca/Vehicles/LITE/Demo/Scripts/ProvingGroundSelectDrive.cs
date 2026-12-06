using LaFinca.Vehicles.InputSystem;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LaFinca.Vehicles.Samples
{
    /// <summary>
    /// The proving ground's vehicle select and drive loop. Select: left/right (A/D, d-pad) picks one of the cars parked in the
    /// garage, Enter or Space (gamepad South) drives it. Drive: each car carries a <see cref="VehicleLocomotionInputReader"/>
    /// with the package's default actions, and only the chosen car's reader is enabled; R (gamepad North) puts the car back on
    /// its wheels and Esc (gamepad Start or East) returns it to its bay and reopens the selection.
    /// </summary>
    /// <remarks>
    /// While driving, the wheel effects follow one rule: tyre smoke on paved ground only while the tyres slip, dust on loose
    /// ground while the car moves, nothing on ice. The attribute stars and texts are plain serialized values; a car without
    /// them shows no stars. The PRO sample extends this loop (<c>ProvingGroundProSelectDrive</c>) with the PRO camera rig and
    /// actions.
    /// </remarks>
    [AddComponentMenu("Midgard Drive/Samples/Proving Ground Select And Drive")]
    [DisallowMultipleComponent]
    public class ProvingGroundSelectDrive : MonoBehaviour
    {
        public const string DustSystemName = "Dust";
        public const string SmokeSystemName = "Smoke";

        [SerializeField, Tooltip("The cars to choose from, each with a VehicleLocomotionInputReader.")]
        private MidgardDriveVehicle[] vehicles = new MidgardDriveVehicle[0];

        [SerializeField, Tooltip("Display name per car.")]
        private string[] labels = new string[0];

        [SerializeField, Tooltip("Preset name per car, shown under its name.")]
        private string[] presets = new string[0];

        [SerializeField, Tooltip("Camera of the selection screen.")]
        private Camera selectCamera;

        [SerializeField, Tooltip("Chase camera while driving.")]
        private Camera driveCamera;

        [SerializeField, Min(0), Tooltip("Car selected when the scene starts.")]
        private int startIndex = 1;

        [SerializeField, Tooltip("Title over the selection panel.")]
        private string title = "Midgard Drive";

        [SerializeField, Tooltip("Acceleration stars per car, 0 to 5.")]
        private float[] accelerationStars = new float[0];

        [SerializeField, Tooltip("Top speed stars per car, 0 to 5.")]
        private float[] topSpeedStars = new float[0];

        [SerializeField, Tooltip("Handling stars per car, 0 to 5.")]
        private float[] handlingStars = new float[0];

        [SerializeField, Tooltip("Measured acceleration per car, shown next to its stars.")]
        private string[] accelerationText = new string[0];

        [SerializeField, Tooltip("Measured top speed per car, shown next to its stars.")]
        private string[] topSpeedText = new string[0];

        [SerializeField, Tooltip("Measured handling per car, shown next to its stars.")]
        private string[] handlingText = new string[0];

        [SerializeField, Tooltip("Tyre marks printed under the driven car (optional).")]
        private ProvingGroundSkidMarks skidMarks;

        [SerializeField, Min(0.01f), Tooltip("Smoothing time of the chase camera's heading, in seconds.")]
        private float cameraYawTime = 0.3f;

        [SerializeField, Tooltip("Chase camera distance behind the car, in meters.")]
        private float cameraDistance = 7.2f;

        [SerializeField, Tooltip("Chase camera height above the car, in meters.")]
        private float cameraHeight = 2.5f;

        [SerializeField, Min(0f), Tooltip("Chase camera: gap kept to a slope or wall between the car and the camera, in meters.")]
        private float cameraClearance = 0.3f;

        [SerializeField, Min(0f), Tooltip("Chase camera: lowest height above the ground under it, in meters.")]
        private float cameraMinGroundHeight = 0.6f;

        [SerializeField, Tooltip("Chase camera: surfaces it keeps clear of.")]
        private LayerMask cameraClearanceMask = Physics.DefaultRaycastLayers;

        private bool _driving;
        private int _index;
        private Vector3[] _homePositions;
        private Quaternion[] _homeRotations;
        private VehicleLocomotionInputReader[] _readers;
        private GUIStyle _big, _small, _hint, _stat, _statValue;
        private Texture2D _star;
        private float _cameraYaw, _cameraYawVelocity;

        public bool IsDriving => _driving;
        public int SelectedIndex => _index;
        public MidgardDriveVehicle Current => vehicles.Length > 0 ? vehicles[_index] : null;
        public int VehicleCount => vehicles.Length;
        protected Camera DriveCamera => driveCamera;

        protected virtual void Awake()
        {
            _homePositions = new Vector3[vehicles.Length];
            _homeRotations = new Quaternion[vehicles.Length];
            _readers = new VehicleLocomotionInputReader[vehicles.Length];
            for (int i = 0; i < vehicles.Length; i++)
            {
                _homePositions[i] = vehicles[i].transform.position;
                _homeRotations[i] = vehicles[i].transform.rotation;
                _readers[i] = vehicles[i].GetComponent<VehicleLocomotionInputReader>();
            }
            _index = Mathf.Clamp(startIndex, 0, Mathf.Max(0, vehicles.Length - 1));
            EnterSelect(snapCamera: true);
        }

        private void Update()
        {
            if (Current == null) return;
            if (_driving) UpdateDrive();
            else UpdateSelect();
        }

        /// <summary>Selects a car on the selection screen (wraps around).</summary>
        public void Select(int index)
        {
            if (vehicles.Length == 0) return;
            _index = ((index % vehicles.Length) + vehicles.Length) % vehicles.Length;
        }

        /// <summary>Starts driving the selected car.</summary>
        public void Drive() => EnterDrive();

        /// <summary>Returns every car to its bay and reopens the selection.</summary>
        public void BackToSelect() => EnterSelect(snapCamera: true);

        // ---- extension points (the PRO sample)

        /// <summary>Called for every car with whether it is the one being driven now (false for all on the selection screen).</summary>
        protected virtual void SetCarDriven(MidgardDriveVehicle car, int index, bool driven)
        {
            if (_readers[index] != null) _readers[index].enabled = driven;
        }

        /// <summary>Called when the drive camera turns on for <paramref name="car"/>.</summary>
        protected virtual void OnDriveCameraStarted(MidgardDriveVehicle car) { }

        /// <summary>Called when a car is put back on its wheels or in its bay.</summary>
        protected virtual void OnCarMoved(MidgardDriveVehicle car) { }

        /// <summary>True when another component drives the camera while driving; the chase below then stays off.</summary>
        protected virtual bool CameraDrivenElsewhere => false;

        /// <summary>Text after the speed in the driving panel.</summary>
        protected virtual string DriveStatus(MidgardDriveVehicle car) => "";

        /// <summary>The key help of the driving panel.</summary>
        protected virtual string DriveHelp =>
            "W / ↑ accelerate     S / ↓ brake, reverse\nA D / ← → steer     Space handbrake\nR reset     Esc vehicle select";

        /// <summary>Draws extra elements in the driving panel (<paramref name="panel"/> is its rectangle on screen).</summary>
        protected virtual void DrawDriveExtras(MidgardDriveVehicle car, Rect panel) { }

        // ---- selection

        private void UpdateSelect()
        {
            if (Pressed(Key.LeftArrow, Key.A) || PadPressed(p => p.dpad.left)) Select(_index - 1);
            if (Pressed(Key.RightArrow, Key.D) || PadPressed(p => p.dpad.right)) Select(_index + 1);
            if (Pressed(Key.Enter, Key.NumpadEnter, Key.Space) || PadPressed(p => p.buttonSouth))
            {
                EnterDrive();
                return;
            }
            FrameSelected(Time.deltaTime * 4f);
        }

        private void EnterSelect(bool snapCamera)
        {
            _driving = false;
            for (int i = 0; i < vehicles.Length; i++)
            {
                SetCarDriven(vehicles[i], i, false);
                vehicles[i].TeleportToPose(_homePositions[i], _homeRotations[i]);   // back to the bays (also stops the motor)
                OnCarMoved(vehicles[i]);
                if (skidMarks != null) skidMarks.Break(vehicles[i]);
                SetWheelFx(vehicles[i], null, 0f);
            }
            if (selectCamera != null) selectCamera.gameObject.SetActive(true);
            if (driveCamera != null) driveCamera.gameObject.SetActive(false);
            if (snapCamera) FrameSelected(1f);
        }

        // The camera stands in front of the chosen car's bay, a little to the side, and looks at it.
        private void FrameSelected(float blend)
        {
            if (selectCamera == null) return;
            Vector3 home = _homePositions[_index];
            Quaternion rot = _homeRotations[_index];
            Vector3 forward = rot * Vector3.forward, right = rot * Vector3.right;
            Vector3 position = home + forward * 8.8f - right * 1.8f + Vector3.up * 2.2f;
            Quaternion look = Quaternion.LookRotation(home + Vector3.up * 0.35f - position);
            var t = selectCamera.transform;
            t.SetPositionAndRotation(Vector3.Lerp(t.position, position, Mathf.Clamp01(blend)), Quaternion.Slerp(t.rotation, look, Mathf.Clamp01(blend)));
        }

        // ---- driving

        private void EnterDrive()
        {
            if (Current == null) return;
            _driving = true;
            for (int i = 0; i < vehicles.Length; i++) SetCarDriven(vehicles[i], i, i == _index);
            if (selectCamera != null) selectCamera.gameObject.SetActive(false);
            if (driveCamera != null)
            {
                driveCamera.gameObject.SetActive(true);
                var car = Current.transform;
                _cameraYaw = FlatYaw(car.forward);
                _cameraYawVelocity = 0f;
                driveCamera.transform.SetPositionAndRotation(ClearChase(car, ChasePosition(car.position, _cameraYaw)), car.rotation);
                OnDriveCameraStarted(Current);
            }
        }

        private void UpdateDrive()
        {
            var chassis = Current;
            if (Pressed(Key.Escape) || PadPressed(p => p.startButton) || PadPressed(p => p.buttonEast))
            {
                EnterSelect(snapCamera: true);
                return;
            }
            if (Pressed(Key.R) || PadPressed(p => p.buttonNorth))
            {
                var t = chassis.transform;
                Vector3 flatForward = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
                if (flatForward.sqrMagnitude < 0.01f) flatForward = Vector3.forward;
                chassis.TeleportToPose(t.position + Vector3.up * 1.2f, Quaternion.LookRotation(flatForward, Vector3.up));
                if (skidMarks != null) skidMarks.Break(chassis);
                OnCarMoved(chassis);
            }
            UpdateWheelFx(chassis);
            if (skidMarks != null) skidMarks.Track(chassis);
        }

        private static bool Pressed(params Key[] keys)
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return false;
            foreach (var key in keys)
                if (keyboard[key].wasPressedThisFrame) return true;
            return false;
        }

        private static bool PadPressed(System.Func<Gamepad, UnityEngine.InputSystem.Controls.ButtonControl> button)
        {
            var pad = Gamepad.current;
            return pad != null && button(pad).wasPressedThisFrame;
        }

        // The chase camera's heading follows the car's travel (half nose, half velocity once it moves), smoothed with
        // cameraYawTime; the position follows that heading tightly and the field of view opens a little with speed.
        private void LateUpdate()
        {
            if (!_driving || driveCamera == null || Current == null) return;
            if (CameraDrivenElsewhere) return;
            var car = Current.transform;
            Vector3 velocity = Vector3.ProjectOnPlane(Current.Velocity, Vector3.up);
            Vector3 nose = Vector3.ProjectOnPlane(car.forward, Vector3.up).normalized;
            Vector3 heading = nose;
            if (velocity.magnitude > 3f && Vector3.Dot(velocity, nose) > 0f) heading = (nose + velocity.normalized).normalized;
            _cameraYaw = Mathf.SmoothDampAngle(_cameraYaw, FlatYaw(heading), ref _cameraYawVelocity, cameraYawTime);
            var t = driveCamera.transform;
            float k = 1f - Mathf.Exp(-12f * Time.deltaTime);
            // Kept out of the ground: on a descent the slope behind the car rises above the chase position
            t.position = Vector3.Lerp(t.position, ClearChase(car, ChasePosition(car.position, _cameraYaw)), k);
            t.position = VehicleCameraClearance.KeepAboveGround(t.position, car.position + Vector3.up * 1.2f, car, cameraClearanceMask, cameraMinGroundHeight);
            Vector3 ahead = Quaternion.Euler(0f, _cameraYaw, 0f) * Vector3.forward;
            t.rotation = Quaternion.LookRotation(car.position + ahead * 3f + Vector3.up * 0.9f - t.position);
            driveCamera.fieldOfView = Mathf.Lerp(driveCamera.fieldOfView, Mathf.Lerp(58f, 68f, Mathf.InverseLerp(5f, 35f, velocity.magnitude)), k);
        }

        private Vector3 ChasePosition(Vector3 carPosition, float yaw) =>
            carPosition - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * cameraDistance + Vector3.up * cameraHeight;

        // The chase position kept clear of the ground and walls, checked from just above the car
        private Vector3 ClearChase(Transform car, Vector3 desired) =>
            VehicleCameraClearance.Apply(car.position + Vector3.up * 1.2f, desired, car, cameraClearanceMask, cameraClearance, cameraMinGroundHeight);

        private static float FlatYaw(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

        // ---- wheel effects

        private void UpdateWheelFx(MidgardDriveVehicle chassis)
        {
            float speed = chassis.Velocity.magnitude;
            var slip = chassis.GetAggregatedSlipSnapshot();
            float slipAmount = Mathf.Max(slip.MaxAbsSidewaysSlip, slip.MaxAbsForwardSlip * 0.6f);
            string surface = SurfaceUnder(chassis.transform);
            if (surface == "paved")
                SetWheelFx(chassis, SmokeSystemName, slipAmount > 0.35f && speed > 1.5f ? Mathf.Lerp(10f, 60f, Mathf.InverseLerp(0.35f, 1f, slipAmount)) : 0f);
            else if (surface == "ice")
                SetWheelFx(chassis, null, 0f);
            else
                SetWheelFx(chassis, DustSystemName, speed > 2f ? Mathf.Lerp(6f, 50f, Mathf.InverseLerp(2f, 22f, speed)) + 30f * Mathf.Clamp01(slipAmount) : 0f);
        }

        // Ground kind from the collider name under the car (srf=asphalt, srf=concrete, srf=ice; anything else is loose).
        private static string SurfaceUnder(Transform car)
        {
            var hits = Physics.RaycastAll(car.position + Vector3.up * 2f, Vector3.down, 6f);
            float best = float.MaxValue;
            string kind = "loose";
            foreach (var hit in hits)
            {
                if (hit.collider.transform.IsChildOf(car) || hit.distance >= best) continue;
                best = hit.distance;
                string n = hit.collider.name;
                kind = n.Contains("srf=asphalt") || n.Contains("srf=concrete") ? "paved" : n.Contains("srf=ice") ? "ice" : "loose";
            }
            return kind;
        }

        // Emits from the named system at `rate` particles per second in world space; every other wheel system goes quiet.
        private static void SetWheelFx(MidgardDriveVehicle chassis, string systemName, float rate)
        {
            foreach (var ps in chassis.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.name != DustSystemName && ps.name != SmokeSystemName) continue;
                bool on = ps.name == systemName && rate > 0f;
                var main = ps.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;   // the trail stays behind a moving car
                var emission = ps.emission;
                emission.rateOverTime = on ? rate : 0f;
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                if (on)
                {
                    renderer.enabled = true;
                    if (!ps.isPlaying) ps.Play(true);
                }
                else if (ps.isPlaying && ps.particleCount == 0)
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        // ---- attribute stars

        private float Pick(float[] values) => _index < values.Length ? values[_index] : 0f;
        private string Pick(string[] values) => _index < values.Length ? values[_index] : "";
        private bool HasStars => accelerationStars.Length > 0 || topSpeedStars.Length > 0 || handlingStars.Length > 0;

        // Label on the left, five stars in the middle (half stars clipped from the full one), the measured value on the right.
        private void StatRow(float y, string name, float stars, string value)
        {
            float h = Screen.height, size = h * 0.036f, gap = size * 0.18f;
            float rowWidth = size * 5f + gap * 4f;
            float x0 = Screen.width * 0.5f - rowWidth * 0.5f;
            _stat ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(h * 0.024f), alignment = TextAnchor.MiddleRight, normal = { textColor = Color.white } };
            _statValue ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(h * 0.02f), alignment = TextAnchor.MiddleLeft, normal = { textColor = new Color(1f, 0.85f, 0.6f) } };
            GUI.Label(new Rect(0f, y, x0 - size * 0.6f, size), name, _stat);
            if (_star == null) _star = MakeStar(64);
            for (int i = 0; i < 5; i++)
            {
                var r = new Rect(x0 + i * (size + gap), y, size, size);
                GUI.color = new Color(1f, 1f, 1f, 0.22f);
                GUI.DrawTexture(r, _star);
                float fill = Mathf.Clamp01(stars - i);
                if (fill > 0f)
                {
                    GUI.color = new Color(1f, 0.78f, 0.22f);
                    GUI.DrawTextureWithTexCoords(new Rect(r.x, r.y, r.width * fill, r.height), _star, new Rect(0f, 0f, fill, 1f));
                }
            }
            GUI.color = Color.white;
            GUI.Label(new Rect(x0 + rowWidth + size * 0.6f, y, Screen.width, size), value, _statValue);
        }

        // A five-point star as a white alpha mask, 2x2 supersampled.
        private static Texture2D MakeStar(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pts = new Vector2[10];
            for (int k = 0; k < 10; k++)
            {
                float a = Mathf.PI / 2f + k * Mathf.PI / 5f, r = (k % 2 == 0 ? 0.48f : 0.2f) * n;
                pts[k] = new Vector2(n * 0.5f + Mathf.Cos(a) * r, n * 0.52f + Mathf.Sin(a) * r);
            }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int inside = 0;
                    for (int sy = 0; sy < 2; sy++)
                        for (int sx = 0; sx < 2; sx++)
                            if (Inside(pts, new Vector2(x + 0.25f + sx * 0.5f, y + 0.25f + sy * 0.5f))) inside++;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, inside / 4f));
                }
            tex.Apply();
            return tex;
        }

        private static bool Inside(Vector2[] poly, Vector2 p)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) c = !c;
            return c;
        }

        // ---- on-screen text

        private void OnGUI()
        {
            if (Current == null) return;
            _big ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.height * 0.055f), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            _small ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.height * 0.026f), alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1f, 0.93f, 0.8f) } };
            _hint ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.height * 0.022f), alignment = TextAnchor.UpperLeft, normal = { textColor = Color.white } };
            float w = Screen.width, h = Screen.height;
            if (!_driving)
            {
                float top = HasStars ? 0.6f : 0.72f;
                GUI.color = new Color(0f, 0f, 0f, 0.5f);
                GUI.DrawTexture(new Rect(0f, h * top, w, h * (1f - top)), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(0f, h * (top + 0.01f), w, h * 0.045f), title, _small);
                string label = _index < labels.Length ? labels[_index] : Current.name;
                GUI.Label(new Rect(0f, h * (top + 0.05f), w, h * 0.08f), "◀     " + label + "     ▶", _big);
                string preset = _index < presets.Length ? presets[_index] : "";
                GUI.Label(new Rect(0f, h * (top + 0.13f), w, h * 0.04f), (preset.Length > 0 ? preset + " preset   •   " : "") + (_index + 1) + " / " + vehicles.Length, _small);
                if (HasStars)
                {
                    StatRow(h * 0.78f, "Acceleration", Pick(accelerationStars), Pick(accelerationText));
                    StatRow(h * 0.828f, "Top speed", Pick(topSpeedStars), Pick(topSpeedText));
                    StatRow(h * 0.876f, "Handling", Pick(handlingStars), Pick(handlingText));
                }
                GUI.Label(new Rect(0f, h * 0.935f, w, h * 0.045f), "← →  choose      Enter  drive", _small);
            }
            else
            {
                float kmh = Current.Velocity.magnitude * 3.6f;
                string help = DriveHelp;
                int lines = help.Split('\n').Length;
                var panel = new Rect(16f, 16f, h * 0.62f, h * (0.08f + 0.034f * lines));
                GUI.color = new Color(0f, 0f, 0f, 0.4f);
                GUI.DrawTexture(panel, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(28f, 24f, w, h * 0.05f), $"{(_index < labels.Length ? labels[_index] : Current.name)}   {kmh:0} km/h{DriveStatus(Current)}", _hint);
                GUI.Label(new Rect(28f, 24f + h * 0.04f, w, h * 0.04f * lines), help, _hint);
                DrawDriveExtras(Current, panel);
            }
        }
    }
}
