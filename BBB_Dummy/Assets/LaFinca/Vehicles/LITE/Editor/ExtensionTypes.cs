using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// Whether an installed package declares a concrete type for one of the Core's extension slots (for example a
    /// <see cref="VehicleDriftProfileAsset"/> or a <see cref="VehicleSurfaceProfileAsset"/>, which the PRO tier ships).
    /// Found with <see cref="TypeCache"/>, like the module descriptors: no network call, no license check.
    /// </summary>
    public static class ExtensionTypes
    {
        private static readonly Dictionary<Type, bool> Cache = new Dictionary<Type, bool>();

        /// <summary>True when a non-abstract subclass or implementation of <typeparamref name="T"/> exists in the project.</summary>
        public static bool HasConcrete<T>() => HasConcrete(typeof(T));

        /// <inheritdoc cref="HasConcrete{T}"/>
        public static bool HasConcrete(Type baseType)
        {
            if (baseType == null) return false;
            if (Cache.TryGetValue(baseType, out var known)) return known;
            var found = TypeCache.GetTypesDerivedFrom(baseType).Any(type => !type.IsAbstract && !type.IsInterface);
            Cache[baseType] = found;
            return found;
        }
    }
}
