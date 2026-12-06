using UnityEngine;

namespace LaFinca.Vehicles
{
    /// <summary>
    /// A second surface source on a collider's GameObject that resolves the surface per contact point, for colliders
    /// whose surface varies across them (a painted Terrain, for instance).
    /// </summary>
    /// <remarks>
    /// The Terrain implementation (<c>VehicleTerrainSurfaceAuthoring</c>) now lives in the optional
    /// <c>LaFinca.Vehicles.Terrain</c> assembly.
    /// </remarks>
    public interface IVehicleSurfacePointSource
    {
        /// <summary>True, with the category, when this source maps the surface at <paramref name="worldPoint"/>.</summary>
        bool TryResolveCategoryAt(Collider collider, Vector3 worldPoint, out VehicleSurfaceCategory category);

        /// <summary>True, with a non-null profile, when this source maps the surface at
        /// <paramref name="worldPoint"/>.</summary>
        bool TryResolveProfileAt(Collider collider, Vector3 worldPoint, out VehicleSurfaceProfileAsset profile);
    }
}
