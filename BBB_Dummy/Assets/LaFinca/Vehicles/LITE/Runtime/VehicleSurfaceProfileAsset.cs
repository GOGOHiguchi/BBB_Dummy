namespace LaFinca.Vehicles
{
    /// <summary>
    /// A surface material a <see cref="VehicleSurfaceAuthoring"/> (or a point source such as the Terrain integration)
    /// can name: grip, rolling resistance, top speed and downforce for vehicles on that ground. Identity is the
    /// inherited <see cref="DefinitionAsset.Id"/>, which is what <see cref="VehicleSurfaceProfileSnapshot.ProfileId"/>
    /// reports.
    /// </summary>
    /// <remarks>
    /// The surface component keeps its serialized <c>surfaceProfile</c> reference typed as this base, so authored
    /// references survive the move without any data migration. The LITE package ships no subclass: the slot is hidden
    /// in the Inspector, surface categories keep working, and the motor drives every surface with asphalt grip (the
    /// neutral snapshot).
    /// </remarks>
    public abstract class VehicleSurfaceProfileAsset : DefinitionAsset
    {
    }
}
