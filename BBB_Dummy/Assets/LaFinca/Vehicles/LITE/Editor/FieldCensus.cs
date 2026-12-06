using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// How prominently a serialized field is shown.
    /// </summary>
    public enum FieldTier
    {
        /// <summary>Needed to get a vehicle working. Always visible.</summary>
        Beginner = 0,
        /// <summary>Common tuning. Visible in the default view.</summary>
        Normal = 1,
        /// <summary>Expert tuning. Inside the collapsed Advanced group.</summary>
        Advanced = 2,
        /// <summary>Wired automatically or owned by the product. Never shown.</summary>
        Internal = 3,
        /// <summary>Computed from other fields. Shown read-only inside Advanced.</summary>
        Derived = 4,
        /// <summary>Diagnostics. Inside the collapsed Debug group.</summary>
        Debug = 5,
        /// <summary>Kept for compatibility. Only shown inside Deprecated, with a warning.</summary>
        Deprecated = 6,
    }

    /// <summary>One classified serialized field: tier, section, label and tooltip.</summary>
    public sealed class FieldCensusEntry
    {
        public FieldCensusEntry(string path, FieldTier tier, string section, string label, string tooltip,
            Func<SerializedObject, bool> visibleWhen = null)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            Tier = tier;
            Section = section ?? string.Empty;
            Label = label ?? string.Empty;
            Tooltip = tooltip ?? string.Empty;
            VisibleWhen = visibleWhen;
        }

        /// <summary>SerializedProperty path, relative to the object (e.g. <c>frontAxleSuspension.frequencyHz</c>).</summary>
        public string Path { get; }
        public FieldTier Tier { get; }
        public string Section { get; }
        public string Label { get; }
        public string Tooltip { get; }

        /// <summary>Optional condition (e.g. override fields only while the override is on). Null = always.</summary>
        public Func<SerializedObject, bool> VisibleWhen { get; }

        public bool IsInDefaultView => Tier == FieldTier.Beginner || Tier == FieldTier.Normal;
        public bool IsNeverShown => Tier == FieldTier.Internal;
    }

    /// <summary>The classified fields of one serialized type, in display order.</summary>
    public sealed class TypeCensus
    {
        private readonly List<FieldCensusEntry> _entries = new List<FieldCensusEntry>();
        private readonly Dictionary<string, FieldCensusEntry> _byPath = new Dictionary<string, FieldCensusEntry>(StringComparer.Ordinal);

        internal TypeCensus(Type type, string title)
        {
            Type = type;
            Title = title;
        }

        public Type Type { get; }

        /// <summary>Display name of the component or asset in the Inspector.</summary>
        public string Title { get; }

        /// <summary>Fields that are serialized containers (structs) whose children are classified one by one.</summary>
        public ISet<string> Containers { get; } = new HashSet<string>(StringComparer.Ordinal);

        public IReadOnlyList<FieldCensusEntry> Entries => _entries;

        public TypeCensus Add(string path, FieldTier tier, string section, string label, string tooltip,
            Func<SerializedObject, bool> visibleWhen = null)
        {
            var entry = new FieldCensusEntry(path, tier, section, label, tooltip, visibleWhen);
            if (_byPath.ContainsKey(path))
            {
                throw new InvalidOperationException($"Field census: {Type.Name}.{path} is classified twice.");
            }

            _byPath.Add(path, entry);
            _entries.Add(entry);
            return this;
        }

        /// <summary>Declares a serialized struct field whose children are classified individually.</summary>
        public TypeCensus Container(string path)
        {
            Containers.Add(path);
            return this;
        }

        public bool TryGet(string path, out FieldCensusEntry entry) => _byPath.TryGetValue(path, out entry);

        public FieldCensusEntry Get(string path) =>
            _byPath.TryGetValue(path, out var entry)
                ? entry
                : throw new KeyNotFoundException($"Field census: {Type.Name}.{path} is not classified.");

        /// <summary>Sections in first-use order.</summary>
        public IEnumerable<string> Sections => _entries.Select(entry => entry.Section).Distinct();
    }

    /// <summary>
    /// Supplies the census of one package's types. Each Editor assembly of the product declares one; the registry finds
    /// them with <see cref="TypeCache"/>, so an add-on extends the census without the Core knowing it.
    /// </summary>
    public abstract class FieldCensusProvider
    {
        public abstract void Register(FieldCensusBuilder builder);
    }

    /// <summary>Collects the type censuses from the providers.</summary>
    public sealed class FieldCensusBuilder
    {
        internal readonly Dictionary<Type, TypeCensus> Types = new Dictionary<Type, TypeCensus>();

        public TypeCensus For<T>(string title) => For(typeof(T), title);

        public TypeCensus For(Type type, string title)
        {
            if (Types.ContainsKey(type))
            {
                throw new InvalidOperationException($"Field census: {type.FullName} is registered twice.");
            }

            var census = new TypeCensus(type, title);
            Types.Add(type, census);
            return census;
        }
    }

    /// <summary>The field census of every product type. Built once per domain reload.</summary>
    public static class FieldCensus
    {
        private static Dictionary<Type, TypeCensus> _types;

        public static IReadOnlyCollection<TypeCensus> All => Load().Values;

        public static bool TryGet(Type type, out TypeCensus census) => Load().TryGetValue(type, out census);

        public static TypeCensus For(Type type) =>
            Load().TryGetValue(type, out var census)
                ? census
                : throw new KeyNotFoundException($"Field census: {type.FullName} has no census.");

        public static TypeCensus For<T>() => For(typeof(T));

        private static Dictionary<Type, TypeCensus> Load()
        {
            if (_types != null)
            {
                return _types;
            }

            var builder = new FieldCensusBuilder();
            foreach (var providerType in TypeCache.GetTypesDerivedFrom<FieldCensusProvider>()
                         .Where(type => !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) != null)   // test doubles with arguments are skipped
                         .OrderBy(type => type.FullName, StringComparer.Ordinal))
            {
                ((FieldCensusProvider)Activator.CreateInstance(providerType)).Register(builder);
            }

            _types = builder.Types;
            return _types;
        }

        /// <summary>
        /// The serialized property paths Unity shows for <paramref name="serializedObject"/>, descending only into the
        /// containers the census declares. Used by the census tests to prove every field is classified.
        /// </summary>
        public static List<string> EnumerateSerializedPaths(SerializedObject serializedObject, TypeCensus census)
        {
            var paths = new List<string>();
            var iterator = serializedObject.GetIterator();
            var enterChildren = true;
            while (iterator.NextVisible(enterChildren))
            {
                enterChildren = census != null && census.Containers.Contains(iterator.propertyPath);
                if (iterator.propertyPath == "m_Script")
                {
                    continue;
                }

                if (census != null && census.Containers.Contains(iterator.propertyPath))
                {
                    continue;
                }

                paths.Add(iterator.propertyPath);
            }

            return paths;
        }
    }
}
