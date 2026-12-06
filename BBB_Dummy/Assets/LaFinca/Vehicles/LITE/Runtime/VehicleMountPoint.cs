using UnityEngine;

namespace LaFinca.Vehicles
{
    [AddComponentMenu("Midgard Drive/Vehicle Mount Point")]
    [HelpURL(VehicleDocumentationLinks.VehicleMountPoint)]
    [DisallowMultipleComponent]
    public sealed class VehicleMountPoint : MonoBehaviour
    {
        // A mount point is a named socket on the chassis. Add-ons look it up by this id (ordinal comparison); the Core
        // attaches no meaning to the name.
        [SerializeField, Tooltip("Name of this mount point on the vehicle, e.g. Front or Top. Add-ons look mount points up by this id.")]
        private string mountId;

        // Every mount point authored in the project has its mountId (CombatKitF4bContractTests); the orphan mountType
        // keys left in 7 prefab and scene files are not read and go on their next re-save.
        [SerializeField]
        private Transform attachPoint;

        /// <summary>
        /// The mount point's id, as authored.
        /// </summary>
        public string MountId => mountId ?? string.Empty;
        public Transform AttachPoint => attachPoint != null ? attachPoint : transform;
    }
}
