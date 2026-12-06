using UnityEngine;

namespace LaFinca.Vehicles
{
    [AddComponentMenu("Midgard Drive/Vehicle Surface Authoring")]
    [HelpURL(VehicleDocumentationLinks.VehicleSurfaceAuthoring)]
    [DisallowMultipleComponent]
    public sealed class VehicleSurfaceAuthoring : MonoBehaviour
    {
        [SerializeField]
        private VehicleSurfaceCategory category = VehicleSurfaceCategory.None;

        // The material axis, orthogonal to the geometric role above. Without PRO the slot is empty and hidden.
        [SerializeField]
        private VehicleSurfaceProfileAsset surfaceProfile;

        public VehicleSurfaceCategory Category => category;
        public VehicleSurfaceProfileAsset SurfaceProfile => surfaceProfile;

        public void SetCategory(VehicleSurfaceCategory value)
        {
            category = value;
        }

        public void SetSurfaceProfile(VehicleSurfaceProfileAsset value)
        {
            surfaceProfile = value;
        }

        public static VehicleSurfaceCategory ResolveCategory(Collider collider)
        {
            if (collider == null)
            {
                return VehicleSurfaceCategory.None;
            }

            var surface = collider.GetComponentInParent<VehicleSurfaceAuthoring>();
            return surface != null ? surface.Category : VehicleSurfaceCategory.None;
        }

        // Overload for the geometric-role axis, mirroring ResolveProfile's worldPoint-aware resolution.
        // ResolveCategory(Collider) above is byte-identical and untouched — it has 11+ existing call sites across
        // production and PlayMode harnesses that have no need for per-region Terrain resolution. The Terrain source
        // answers only for its TerrainCollider (the old gate) and returns false where the old code fell through, so the
        // result is the same.
        public static VehicleSurfaceCategory ResolveCategory(Collider collider, Vector3 worldPoint)
        {
            if (collider != null
                && collider.TryGetComponent(out IVehicleSurfacePointSource pointSource)
                && pointSource.TryResolveCategoryAt(collider, worldPoint, out VehicleSurfaceCategory pointCategory))
            {
                return pointCategory;
            }

            return ResolveCategory(collider);
        }

        // Resolves the material profile beside ResolveCategory, never through it. Null (missing collider, missing
        // component or unauthored profile) means the default asphalt behaviour — callers must keep the byte-identical
        // baseline for that case. addendum 2026-09-01: worldPoint feeds the second resolution source (painted Terrain
        // layer, VehicleTerrainSurfaceAuthoring) when the collider is a TerrainCollider authored with it. Any other
        // collider — including an unauthored Terrain — falls through to the per-object lookup below, byte-identical to
        // before. returns the Core base type; the PRO VehicleSurfaceResponse reads its SurfaceProfileDefinition.
        public static VehicleSurfaceProfileAsset ResolveProfile(Collider collider, Vector3 worldPoint)
        {
            if (collider == null)
            {
                return null;
            }

            // Through IVehicleSurfacePointSource, same rule as ResolveCategory(Collider, Vector3).
            if (collider.TryGetComponent(out IVehicleSurfacePointSource pointSource)
                && pointSource.TryResolveProfileAt(collider, worldPoint, out VehicleSurfaceProfileAsset pointProfile))
            {
                return pointProfile;
            }

            var surface = collider.GetComponentInParent<VehicleSurfaceAuthoring>();
            return surface != null ? surface.SurfaceProfile : null;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (!System.Enum.IsDefined(typeof(VehicleSurfaceCategory), category))
            {
                category = VehicleSurfaceCategory.None;
            }
        }
#endif
    }
}
