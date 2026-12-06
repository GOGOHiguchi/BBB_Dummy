using UnityEngine;

namespace LaFinca.Vehicles
{
    /// <summary>
    /// Identity base of the product's ScriptableObject assets.
    /// <para>
    /// The serialized field names are the same (<c>id</c>, <c>displayName</c>), which is what keeps every authored
    /// value when an asset swaps its base class: Unity matches serialized fields by name.
    /// </para>
    /// </summary>
    public abstract class DefinitionAsset : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField, Tooltip("Stable lowercase ID. Example: vehicle.sedan")]
        private string id;

        [SerializeField]
        private string displayName;

        public string Id => id;
        public string DisplayName => displayName;
        public bool HasValidId => IsValidId(id);

#if UNITY_EDITOR
        protected virtual void OnValidate()
        {
            id = NormalizeId(id);
            displayName = displayName?.Trim();
        }
#endif

        // Identifiers are lowercase segments of a-z, 0-9 and '_', separated by single dots.
        internal static string NormalizeId(string rawId)
        {
            return string.IsNullOrWhiteSpace(rawId)
                ? string.Empty
                : rawId.Trim().ToLowerInvariant();
        }

        internal static bool IsValidId(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            var previousWasDot = true;

            for (var i = 0; i < value.Length; i++)
            {
                var character = value[i];

                if (character == '.')
                {
                    if (previousWasDot)
                    {
                        return false;
                    }

                    previousWasDot = true;
                    continue;
                }

                if (!(character is >= 'a' and <= 'z' || character is >= '0' and <= '9' || character == '_'))
                {
                    return false;
                }

                previousWasDot = false;
            }

            return !previousWasDot;
        }
    }
}
