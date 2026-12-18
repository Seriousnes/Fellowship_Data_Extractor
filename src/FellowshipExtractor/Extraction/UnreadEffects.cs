using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

using CUE4Parse.FileProvider;
using CUE4Parse.FileProvider.Vfs;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.IO;
using CUE4Parse.UE4.IO.Objects;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// Effects each asset naming the class holds in a Blueprint variable no graph names.
/// <c>GA_Warmaster_Passive_Talent_MeleeCleaveAbsorbBuff_ReducedDamageReflectDamage</c> holds
/// <c>GE_Warmaster_Talent_MeleeCleaveAbsorbBuff_ReducedDamageReflectDamage_DamageReduction</c> in
/// <c>Damage Reduction Buff Effect</c>, and its graph never names the variable. An effect no asset names is never one:
/// native code can apply it. A package importing the effect with no unread variable holding it, a name map or a config
/// or table path naming it, and a package the walk cannot read each keep the effect from being one.
/// </summary>
public sealed partial class UnreadEffects
{
    private const string BlueprintClass = "Blueprint";
    private const string ClassSuffix = "_C";

    private static readonly string[] TextExtensions = ["ini", "csv"];

    private readonly AbstractFileProvider _provider;
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _packages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _byKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _blueprints = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ulong, string> _byId = [];
    private readonly Lazy<Dictionary<string, List<string>>> _importers;
    private readonly Lazy<Dictionary<string, HashSet<string>>> _namers;
    private readonly Lazy<HashSet<string>> _pathed;

    /// <param name="effects">Each effect's tag name, with its asset name and package.</param>
    public UnreadEffects(
        AbstractFileProvider provider,
        IEnumerable<FAssetData> assets,
        IEnumerable<(string Tag, string Name, string Package)> effects)
    {
        _provider = provider;

        foreach (var asset in assets)
        {
            var package = asset.PackageName.Text;

            if (_known.Add(package)) _byId.TryAdd(FPackageId.FromName(package).id, package);
            if (asset.AssetClass.Text.Contains(BlueprintClass, StringComparison.Ordinal)) _blueprints.Add(package);
        }

        foreach (var (tag, name, package) in effects)
        {
            _names.TryAdd(tag, name);

            if (!_packages.TryAdd(name, package)) continue;

            _byKey.TryAdd(name, name);
            _byKey.TryAdd(name + ClassSuffix, name);
            _byKey.TryAdd(package, name);
        }

        _importers = new(Importers);
        _namers = new(Namers);
        _pathed = new(Pathed);
    }

    /// <summary>Whether each asset naming the effect's class holds it in a Blueprint variable no graph names.</summary>
    public bool Holds(string tag) => Holders(tag).Count > 0;

    /// <summary>
    /// Packages naming the effect's class, for an effect each of them holds in a Blueprint variable no graph names.
    /// Empty for any other effect.
    /// </summary>
    public IReadOnlyList<string> Holders(string tag)
    {
        if (!_names.TryGetValue(tag, out var name) || !_packages.TryGetValue(name, out var package)) return [];

        string[] importers =
        [
            .. _importers.Value.GetValueOrDefault(package, [])
                .Where(importer => !importer.Equals(package, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];

        if (importers.Length == 0 || importers.Any(importer => !_blueprints.Contains(importer))) return [];

        foreach (var importer in importers)
        {
            if (!_provider.TryLoadPackage(importer, out var loaded)) return [];
            if (AppliedEffects.Holding(loaded, name) is not (false, true)) return [];
        }

        var namers = _namers.Value.GetValueOrDefault(name) ?? [];

        if (namers.Any(namer => !namer.Equals(package, StringComparison.OrdinalIgnoreCase) &&
                                !importers.Contains(namer, StringComparer.OrdinalIgnoreCase)))
        {
            return [];
        }

        return _pathed.Value.Contains(name) ? [] : importers;
    }

    /// <summary>The packages importing each package.</summary>
    private Dictionary<string, List<string>> Importers()
    {
        var importers = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var header in ((AbstractVfsFileProvider)_provider).MountedVfs.OfType<IoStoreReader>().Select(reader => reader.ContainerHeader).OfType<FIoContainerHeader>())
        {
            for (var at = 0; at < header.PackageIds.Length && at < header.StoreEntries.Length; at++)
            {
                if (!_byId.TryGetValue(header.PackageIds[at].id, out var importer)) continue;

                foreach (var imported in header.StoreEntries[at].ImportedPackages)
                {
                    if (!_byId.TryGetValue(imported.id, out var package)) continue;
                    if (!importers.TryGetValue(package, out var list)) importers[package] = list = [];

                    list.Add(importer);
                }
            }
        }

        return importers.Count > 0
            ? importers
            : throw new InvalidOperationException("No mounted container's header names the packages a package imports.");
    }

    /// <summary>The packages with an effect's name, class name or package in the name map, for each effect.</summary>
    private Dictionary<string, HashSet<string>> Namers()
    {
        var namers = new ConcurrentDictionary<string, ConcurrentDictionary<string, byte>>(StringComparer.OrdinalIgnoreCase);
        var unread = 0;

        Parallel.ForEach(_known, path =>
        {
            try
            {
                if (!_provider.TryLoadPackage(path, out var package))
                {
                    Interlocked.Increment(ref unread);
                    return;
                }

                foreach (var entry in package.NameMap)
                {
                    if (entry.Name is { } text && _byKey.TryGetValue(text, out var name))
                    {
                        namers.GetOrAdd(name, _ => new(StringComparer.OrdinalIgnoreCase)).TryAdd(path, 0);
                    }
                }
            }
            catch (Exception)
            {
                Interlocked.Increment(ref unread);
            }
        });

        return unread > 0
            ? throw new InvalidOperationException($"{unread} packages have a name map the reader cannot read.")
            : namers.ToDictionary(
                entry => entry.Key,
                entry => entry.Value.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The effects a config or table file names by path.</summary>
    private HashSet<string> Pathed()
    {
        var pathed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (path, file) in _provider.Files)
        {
            if (!TextExtensions.Any(extension => path.EndsWith("." + extension, StringComparison.OrdinalIgnoreCase))) continue;

            foreach (Match match in GamePath().Matches(Encoding.UTF8.GetString(file.Read())))
            {
                foreach (var part in match.Value[(match.Value.LastIndexOf('/') + 1)..].Split('.'))
                {
                    var leaf = part.EndsWith(ClassSuffix, StringComparison.Ordinal) ? part[..^ClassSuffix.Length] : part;

                    if (_packages.ContainsKey(leaf)) pathed.Add(leaf);
                }
            }
        }

        return pathed;
    }

    [GeneratedRegex(@"/Game/[A-Za-z0-9_/\-\.]+")]
    private static partial Regex GamePath();
}
