using UnityEngine;

namespace LaFinca.Vehicles
{
    // The slope thresholds as one asset: the normal.y values that separate ground contacts, ramps (launchable) and walls,
    // and the slope bands with their hysteresis. Without an asset the defaults below apply.
    [CreateAssetMenu(menuName = "Midgard Drive/Slope Threshold Definition", fileName = "NewSlopeThresholdDefinition")]
    [HelpURL(VehicleDocumentationLinks.SlopeThresholdDefinition)]
    public sealed class SlopeThresholdDefinition : ScriptableObject
    {
        // Ground contacts whose normal.y is below this are discarded as noise before any classification runs.
        public const float DefaultContactFilterNormalY = 0.25f;

        // The normal.y under which a surface counts as a wall rather than a ramp (launchable).
        public const float DefaultWallBoundaryNormalY = 0.35f;

        // BotTelemetryLogger's Traversal/Landing boundary for a None-category surface.
        public const float DefaultLandingNormalY = 0.65f;

        [SerializeField, Range(0f, 1f)]
        [Tooltip("Ground contact filter (AIVehicleControllerAdapter). Hits below this normal.y are discarded as noise.")]
        private float contactFilterNormalY = DefaultContactFilterNormalY;

        [SerializeField, Range(0f, 1f)]
        [Tooltip("Launchable/HardBlocker (wall) boundary, shared by AI perception, contact filtering and ramp apron authoring.")]
        private float wallBoundaryNormalY = DefaultWallBoundaryNormalY;

        [SerializeField, Range(0f, 1f)]
        [Tooltip("Traversal/Landing boundary for a None-category surface (BotTelemetryLogger).")]
        private float landingNormalY = DefaultLandingNormalY;

        [Header("Bands")]
        [SerializeField, Range(0f, 0.05f)]
        [Tooltip("Applied on both sides of every band boundary so a normal oscillating at a rotated-box seam does not flicker between two bands every frame.")]
        private float hysteresisMargin = 0.01f;

        public float ContactFilterNormalY => contactFilterNormalY;
        public float WallBoundaryNormalY => wallBoundaryNormalY;
        public float LandingNormalY => landingNormalY;
        public float HysteresisMargin => hysteresisMargin;

#if UNITY_EDITOR
        private void OnValidate()
        {
            contactFilterNormalY = Mathf.Clamp01(contactFilterNormalY);
            wallBoundaryNormalY = Mathf.Clamp01(wallBoundaryNormalY);
            landingNormalY = Mathf.Clamp01(landingNormalY);
            hysteresisMargin = Mathf.Clamp(hysteresisMargin, 0f, 0.05f);
        }
#endif
    }
}
