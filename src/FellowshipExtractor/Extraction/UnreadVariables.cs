using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

using CUE4Parse.FileProvider;
using CUE4Parse.FileProvider.Vfs;
using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.IO;
using CUE4Parse.UE4.IO.Objects;
using CUE4Parse.UE4.Kismet;
using CUE4Parse.UE4.Objects.UObject;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// Blueprint variables no graph names. <c>GA_Firemage_Talent_ExtraResourcesAtStart</c> binds a row to
/// <c>Num of Spirit Points</c>, and its graph assigns a literal 0 instead. A graph names a variable in the package
/// declaring it, or in a package importing that one.
/// </summary>
public sealed class UnreadVariables
{
    private const string DefaultPrefix = "Default__";
    private const string ScriptRoot = "/Script/";
    private const string BlueprintClass = "Blueprint";
    private const string KismetNamespace = "CUE4Parse.UE4.Kismet";
    private const int MaxDepth = 64;

    private static readonly ConditionalWeakTable<AbstractFileProvider, UnreadVariables> Instances = [];

    private static readonly ConcurrentDictionary<Type, Func<object, object?>[]> Members = new();

    private readonly AbstractFileProvider _provider;
    private readonly Lazy<Dictionary<string, List<string>>> _importers;
    private readonly ConcurrentDictionary<string, Lazy<HashSet<(string Owner, string Variable)>?>> _named = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(string Package, string Owner, string Variable), bool> _unread = new();

    private UnreadVariables(AbstractFileProvider provider)
    {
        _provider = provider;
        _importers = new(Importers);
    }

    /// <summary>Whether the property is a Blueprint variable no graph names.</summary>
    public static bool Holds(UObject asset, string property) =>
        asset.Name.StartsWith(DefaultPrefix, StringComparison.Ordinal) &&
        asset.Owner?.Provider is AbstractFileProvider provider &&
        Instances.GetValue(provider, held => new UnreadVariables(held)).Unread(asset, property);

    private bool Unread(UObject asset, string property)
    {
        if (Declaring(asset, property) is not { } type) return false;

        return _unread.GetOrAdd(
            (AbilityPresentationIndex.PackagePath(type.GetPathName()), type.Name, property),
            key => !Packages(key.Package).Any(path => Named(path) is not { } named || named.Contains((key.Owner, key.Variable))));
    }

    /// <summary>The class of the asset's chain with the variable among its own. A native property has none.</summary>
    private static UStruct? Declaring(UObject asset, string property)
    {
        var type = asset.Class?.Load() as UStruct;

        for (var depth = 0; type is not null && depth < MaxDepth; depth++)
        {
            if (type.GetPathName().StartsWith(ScriptRoot, StringComparison.Ordinal)) return null;

            if ((type.ChildProperties ?? []).Any(child => child.Name.Text.Equals(property, StringComparison.OrdinalIgnoreCase)))
            {
                return type;
            }

            type = type.SuperStruct?.Load<UStruct>();
        }

        return null;
    }

    private IEnumerable<string> Packages(string package) => _importers.Value.GetValueOrDefault(package, []).Prepend(package);

    /// <summary>The variables the package's graphs name, with each one's class. Null for a package that does not read.</summary>
    private HashSet<(string Owner, string Variable)>? Named(string path) =>
        _named.GetOrAdd(path, key => new(() => ReadNamed(key))).Value;

    private HashSet<(string Owner, string Variable)>? ReadNamed(string path)
    {
        try
        {
            if (!_provider.TryLoadPackage(path, out var package)) return null;

            var named = new HashSet<(string Owner, string Variable)>(new Comparer());

            foreach (var export in package.GetExports())
            {
                if (export is not UStruct { ScriptBytecode: { Length: > 0 } bytecode }) continue;

                foreach (var statement in bytecode) Visit(statement, named, 0);
            }

            return named;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void Visit(object? node, HashSet<(string Owner, string Variable)> named, int depth)
    {
        if (node is null || depth > MaxDepth) return;

        if (node is Array many)
        {
            foreach (var element in many) Visit(element, named, depth + 1);
            return;
        }

        if (node is FKismetPropertyPointer { New: { Path: { Length: > 0 } path } pointer })
        {
            if (pointer.ResolvedOwner?.Name is { } owner) named.Add((owner, path[^1].Text));
            return;
        }

        foreach (var read in Members.GetOrAdd(node.GetType(), Readers)) Visit(read(node), named, depth + 1);
    }

    private static Func<object, object?>[] Readers(Type type) =>
    [
        .. type.GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Where(field => IsKismet(field.FieldType))
            .Select(field => (Func<object, object?>)field.GetValue),
        .. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.GetIndexParameters().Length == 0 && IsKismet(property.PropertyType))
            .Select(property => (Func<object, object?>)property.GetValue),
    ];

    private static bool IsKismet(Type type) =>
        !type.IsEnum && (type.IsArray ? type.GetElementType() : type) is { IsEnum: false, Namespace: { } named } &&
        named.StartsWith(KismetNamespace, StringComparison.Ordinal);

    /// <summary>The Blueprint packages importing each package.</summary>
    private Dictionary<string, List<string>> Importers()
    {
        var byId = new Dictionary<ulong, string>();
        var blueprints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var asset in AssetRegistry.ReadAssets(_provider))
        {
            var package = asset.PackageName.Text;
            byId.TryAdd(FPackageId.FromName(package).id, package);

            if (asset.AssetClass.Text.Contains(BlueprintClass, StringComparison.Ordinal)) blueprints.Add(package);
        }

        var importers = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var header in ((AbstractVfsFileProvider)_provider).MountedVfs.OfType<IoStoreReader>().Select(reader => reader.ContainerHeader).OfType<FIoContainerHeader>())
        {
            for (var at = 0; at < header.PackageIds.Length && at < header.StoreEntries.Length; at++)
            {
                if (!byId.TryGetValue(header.PackageIds[at].id, out var importer) || !blueprints.Contains(importer)) continue;

                foreach (var imported in header.StoreEntries[at].ImportedPackages)
                {
                    if (!byId.TryGetValue(imported.id, out var package)) continue;
                    if (!importers.TryGetValue(package, out var list)) importers[package] = list = [];

                    list.Add(importer);
                }
            }
        }

        return importers.Count > 0
            ? importers
            : throw new InvalidOperationException("No mounted container's header names the packages a package imports.");
    }

    private sealed class Comparer : IEqualityComparer<(string Owner, string Variable)>
    {
        public bool Equals((string Owner, string Variable) a, (string Owner, string Variable) b) =>
            a.Owner.Equals(b.Owner, StringComparison.OrdinalIgnoreCase) &&
            a.Variable.Equals(b.Variable, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Owner, string Variable) value) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(value.Owner),
                StringComparer.OrdinalIgnoreCase.GetHashCode(value.Variable));
    }
}
