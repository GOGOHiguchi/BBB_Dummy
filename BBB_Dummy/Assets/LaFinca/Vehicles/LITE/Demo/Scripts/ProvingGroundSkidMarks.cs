using System.Collections.Generic;
using UnityEngine;

namespace LaFinca.Vehicles.Samples
{
    /// <summary>
    /// Tyre marks printed live under each wheel of the driven car: dark rubber on paved ground while the tyre slips, a track on
    /// loose ground (sand, dirt, grass, mud) while the tyre rolls, darker with slip, and nothing on ice. One world-space mesh
    /// holds a ring buffer of quads; when it is full the oldest marks are overwritten.
    /// </summary>
    /// <remarks>
    /// The ground kind is read from the name of the collider under the wheel (<c>srf=asphalt</c>, <c>srf=concrete</c>,
    /// <c>srf=ice</c>, <c>srf=mud</c>, <c>srf=grass</c>; anything else counts as loose ground), the naming the proving ground
    /// meshes use. Sample code: a game would read its own surface data instead.
    /// </remarks>
    [AddComponentMenu("Midgard Drive/Samples/Proving Ground Skid Marks")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class ProvingGroundSkidMarks : MonoBehaviour
    {
        [SerializeField, Min(64), Tooltip("Mark segments kept before the oldest are overwritten.")]
        private int maxSegments = 12000;

        [SerializeField, Min(0.05f), Tooltip("Mark width, in meters.")]
        private float markWidth = 0.24f;

        [SerializeField, Min(0.02f), Tooltip("Length of a slip mark segment, in meters.")]
        private float segmentLength = 0.2f;

        [SerializeField, Tooltip("Sideways slip where a mark starts and where it is fully dark.")]
        private Vector2 sidewaysSlip = new Vector2(0.28f, 0.8f);

        [SerializeField, Tooltip("Forward slip (wheelspin, locked wheel) where a mark starts and where it is fully dark.")]
        private Vector2 forwardSlip = new Vector2(0.45f, 1f);

        [SerializeField, Range(0f, 1f), Tooltip("Opacity of a full slip mark on paved ground.")]
        private float pavedOpacity = 0.85f;

        [SerializeField, Range(0f, 1f), Tooltip("Opacity of a full slip mark on loose ground.")]
        private float looseOpacity = 0.4f;

        [SerializeField, Tooltip("Mark colour on paved ground.")]
        private Color pavedColor = new Color(0.05f, 0.05f, 0.05f);

        [SerializeField, Tooltip("Mark colour on loose ground.")]
        private Color looseColor = new Color(0.22f, 0.13f, 0.08f);

        [SerializeField, Min(0f), Tooltip("Height of the marks above the ground, in meters.")]
        private float lift = 0.025f;

        [SerializeField, Range(0f, 1f), Tooltip("Opacity of the track a rolling tyre leaves on loose ground, without slip.")]
        private float looseRollingOpacity = 0.3f;

        [SerializeField, Min(0f), Tooltip("Ground speed (m/s) from which a rolling tyre leaves a track on loose ground.")]
        private float rollingSpeed = 0.8f;

        [SerializeField, Min(0.02f), Tooltip("Segment length of a rolling track on loose ground, in meters.")]
        private float looseSegmentLength = 0.4f;

        [SerializeField, Tooltip("Mark colour on mud.")]
        private Color mudColor = new Color(0.12f, 0.07f, 0.04f);

        [SerializeField, Tooltip("Mark colour on grass.")]
        private Color grassColor = new Color(0.16f, 0.14f, 0.07f);

        private struct Trail
        {
            public bool active;
            public Vector3 point, left, right;
            public float v;
        }

        private Mesh _mesh;
        private Vector3[] _vertices;
        private Color32[] _colors;
        private Vector2[] _uvs;
        private int _next;
        private bool _dirty;
        private readonly Dictionary<WheelCollider, Trail> _trails = new Dictionary<WheelCollider, Trail>();
        private readonly Dictionary<MidgardDriveVehicle, WheelCollider[]> _wheels = new Dictionary<MidgardDriveVehicle, WheelCollider[]>();

        /// <summary>Quads written since the scene started (tests read it).</summary>
        public int SegmentsWritten { get; private set; }

        private void Awake()
        {
            int quads = maxSegments;
            _vertices = new Vector3[quads * 4];
            _colors = new Color32[quads * 4];
            _uvs = new Vector2[quads * 4];
            var triangles = new int[quads * 6];
            for (int i = 0; i < quads; i++)
            {
                int v = i * 4, t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            _mesh = new Mesh { name = "Skid marks", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _mesh.vertices = _vertices;
            _mesh.colors32 = _colors;
            _mesh.uv = _uvs;
            _mesh.triangles = triangles;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);   // world-space marks anywhere on the map
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            var meshRenderer = GetComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            if (meshRenderer.sharedMaterial != null && meshRenderer.sharedMaterial.mainTexture == null)
            {
                var material = new Material(meshRenderer.sharedMaterial) { mainTexture = MakeTreadTexture() };
                meshRenderer.sharedMaterial = material;
            }
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;
        }

        /// <summary>Prints the marks of one car for this frame; call it every frame the car is driven.</summary>
        public void Track(MidgardDriveVehicle chassis)
        {
            if (chassis == null) return;
            if (!_wheels.TryGetValue(chassis, out var wheels))
            {
                wheels = chassis.GetComponentsInChildren<WheelCollider>();
                _wheels[chassis] = wheels;
            }
            foreach (var wheel in wheels) TrackWheel(wheel);
        }

        /// <summary>Ends every trail of a car (teleport, reset), so the next mark does not join the old one.</summary>
        public void Break(MidgardDriveVehicle chassis)
        {
            if (chassis == null || !_wheels.TryGetValue(chassis, out var wheels)) return;
            foreach (var wheel in wheels) _trails.Remove(wheel);
        }

        private void TrackWheel(WheelCollider wheel)
        {
            WheelHit hit = default;
            if (wheel == null || !wheel.enabled || !wheel.gameObject.activeInHierarchy || !wheel.GetGroundHit(out hit))
            {
                if (wheel != null) _trails[wheel] = default;
                return;
            }
            _trails.TryGetValue(wheel, out var trail);

            string ground = hit.collider != null ? hit.collider.name : "";
            bool paved = ground.Contains("srf=asphalt") || ground.Contains("srf=concrete");
            bool ice = ground.Contains("srf=ice");
            bool mud = ground.Contains("srf=mud"), grass = ground.Contains("srf=grass");
            float amount = Mathf.Max(
                Mathf.InverseLerp(sidewaysSlip.x, sidewaysSlip.y, Mathf.Abs(hit.sidewaysSlip)),
                Mathf.InverseLerp(forwardSlip.x, forwardSlip.y, Mathf.Abs(hit.forwardSlip)));
            // Loose ground keeps a rolling track; slip adds to it. Paved ground marks only while the tyre slips.
            bool rolling = false;
            if (!paved && wheel.attachedRigidbody != null)
                rolling = Vector3.ProjectOnPlane(wheel.attachedRigidbody.GetPointVelocity(hit.point), hit.normal).magnitude > rollingSpeed;
            if (ice || (amount <= 0f && !rolling))
            {
                _trails[wheel] = default;
                return;
            }

            Vector3 point = hit.point + hit.normal * lift;
            if (!trail.active || (point - trail.point).sqrMagnitude > 9f)   // a new mark, or the car jumped (reset, teleport)
            {
                _trails[wheel] = new Trail { active = true, point = point, left = point, right = point, v = 0f };
                return;
            }

            Vector3 step = point - trail.point;
            float length = step.magnitude;
            if (length < (paved || amount > 0f ? segmentLength : looseSegmentLength)) return;

            Vector3 side = Vector3.Cross(hit.normal, step / length).normalized * (markWidth * 0.5f);
            Vector3 left = point - side, right = point + side;
            if (trail.left == trail.right)   // the first quad of a mark starts square
            {
                trail.left = trail.point - side;
                trail.right = trail.point + side;
            }

            float opacity = paved ? amount * pavedOpacity
                : Mathf.Max(rolling ? looseRollingOpacity : 0f, amount * looseOpacity + (rolling ? looseRollingOpacity * 0.5f : 0f));
            if (mud) opacity = Mathf.Min(1f, opacity * 1.6f);
            if (grass) opacity *= 0.7f;
            Color color = paved ? pavedColor : mud ? mudColor : grass ? grassColor : looseColor;
            float v1 = trail.v + length / markWidth * 0.25f;
            AddQuad(trail.left, trail.right, left, right, color, opacity, trail.v, v1);

            trail.point = point; trail.left = left; trail.right = right; trail.v = v1;
            _trails[wheel] = trail;
        }

        private void AddQuad(Vector3 l0, Vector3 r0, Vector3 l1, Vector3 r1, Color color, float opacity, float v0, float v1)
        {
            int v = _next * 4;
            _vertices[v] = l0; _vertices[v + 1] = r0; _vertices[v + 2] = l1; _vertices[v + 3] = r1;
            var c = (Color32)new Color(color.r, color.g, color.b, Mathf.Clamp01(opacity));
            _colors[v] = c; _colors[v + 1] = c; _colors[v + 2] = c; _colors[v + 3] = c;
            _uvs[v] = new Vector2(0f, v0); _uvs[v + 1] = new Vector2(1f, v0); _uvs[v + 2] = new Vector2(0f, v1); _uvs[v + 3] = new Vector2(1f, v1);
            _next = (_next + 1) % maxSegments;
            SegmentsWritten++;
            _dirty = true;
        }

        private void LateUpdate()
        {
            if (!_dirty) return;
            _mesh.vertices = _vertices;
            _mesh.colors32 = _colors;
            _mesh.uv = _uvs;
            _dirty = false;
        }

        // Soft edges across the mark and a few tread lines along it: white with alpha, the vertex colour tints it.
        private static Texture2D MakeTreadTexture()
        {
            const int w = 32, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "Skid tread" };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float edge = Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) / 0.18f);
                    float lines = 0.78f + 0.22f * Mathf.Cos(u * Mathf.PI * 2f * 5f);
                    float grain = 0.9f + 0.1f * (((x * 7 + y * 13 + x * y * 3) % 11) / 10f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, edge * lines * grain));
                }
            tex.Apply();
            return tex;
        }
    }
}
