// Prints the evidence the cooked game assets have for each description token of an entity.
//
//   dotnet run --artifacts-path <temp folder> tools/trace.cs -- <type> <id> [<id> ...] [--token <name>] [--export <folder|entities.jsonl>] [--all]
//       <type> is an export $type, such as effect. --export names the export to trace, otherwise the highest
//       output/export-<build>. --all prints every candidate and every referring asset.
//   dotnet run --artifacts-path <temp folder> tools/trace.cs -- asset <name|path> [<name|path> ...] [--function <name>] [--row <key>] [--raw]
//       Every property and Blueprint function of an asset, or the text of an .ini or .csv. --raw prints properties as JSON.
//   dotnet run --artifacts-path <temp folder> tools/trace.cs -- refs <name> [<name> ...]
//       Every asset referring to a name: an asset, a gameplay tag or a curve row.
//
// The installed game's containers are the source, read with the extractor's own readers. The build's artifacts go to a
// folder outside the checkout, so a running export or codex holds none of them.
// Exit codes: 0 traced, 1 found no such entity or asset, 2 bad arguments, or no install, export or mappings.
#:project ../src/FellowshipExtractor/FellowshipExtractor.csproj
#:property TargetFramework=net10.0
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true
#:property NuGetAudit=false

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

using CUE4Parse.FileProvider;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.IO;
using CUE4Parse.UE4.IO.Objects;
using CUE4Parse.UE4.Objects.UObject;

using Fellowship.SDK;
using Fellowship.SDK.Models;

using FellowshipExtractor;
using FellowshipExtractor.Blueprints;
using FellowshipExtractor.Extraction;

Console.OutputEncoding = Encoding.UTF8;

var line = Arguments.Parse(args);

if (line is null)
{
    Console.Error.WriteLine("usage: trace <type> <id> [<id> ...] [--token <name>] [--export <folder|entities.jsonl>] [--all]");
    Console.Error.WriteLine("       trace asset <name|path> [<name|path> ...] [--function <name>] [--row <key>] [--raw]");
    Console.Error.WriteLine("       trace refs <name> [<name> ...]");
    return 2;
}

var isEntity = line.Positional[0] is not ("asset" or "refs");

if (isEntity && !EntityTypes.TryParse(line.Positional[0], out _))
{
    Console.Error.WriteLine(
        $"'{line.Positional[0]}' is not a type. Types: {string.Join(", ", Enum.GetValues<EntityType>().Select(EntityTypes.Slug))}.");
    return 2;
}

var named = line.Positional.Skip(1).ToArray();

if (isEntity && named.FirstOrDefault(id => !int.TryParse(id, out _)) is { } wrong)
{
    Console.Error.WriteLine($"'{wrong}' is not an id. An id is a whole number.");
    return 2;
}

// The checkout is the one the command is run in, wherever the build's artifacts are.
var root = RepositoryRoot.Above(Directory.GetCurrentDirectory()) ?? RepositoryRoot.Folder;

var options = new ExtractorOptions
{
    OutputDir = Path.Combine(root, "output"),
    MappingsDir = Path.Combine(root, "mappings"),
    MappingsFile = Environment.GetEnvironmentVariable("FELLOWSHIP_USMAP"),
    Game = ExtractorOptions.ParseGame(Environment.GetEnvironmentVariable("FELLOWSHIP_UE_VERSION")),
};

try
{
    var export = isEntity ? Export.Find(line.Option("--export"), options) : null;
    var game = new Game(await ProviderFactory.CreateAsync(options));

    var worst = 0;

    foreach (var name in named)
    {
        if (named.Length > 1) Console.WriteLine($"##### {line.Positional[0]} {name}");

        worst = Math.Max(worst, line.Positional[0] switch
        {
            "asset" => Dump.Asset(game, name, line.Option("--function"), line.Option("--row"), line.Has("--raw")),
            "refs" => Dump.References(game, name),
            _ => new Trace(game, export!, line, int.Parse(name, CultureInfo.InvariantCulture)).Run(),
        });

        if (named.Length > 1) Console.WriteLine();
    }

    return worst;
}
catch (Exception missing) when (missing is InstallNotFoundException or FileNotFoundException or DirectoryNotFoundException)
{
    Console.Error.WriteLine(missing.Message);
    return 2;
}

sealed record Arguments(IReadOnlyList<string> Positional, IReadOnlyDictionary<string, string?> Options)
{
    private static readonly string[] Valued = ["--token", "--export", "--function", "--row"];
    private static readonly string[] Flags = ["--all", "--raw"];

    public string? Option(string name) => Options.GetValueOrDefault(name);

    public bool Has(string name) => Options.ContainsKey(name);

    public static Arguments? Parse(string[] args)
    {
        var positional = new List<string>();
        var options = new Dictionary<string, string?>(StringComparer.Ordinal);

        for (var at = 0; at < args.Length; at++)
        {
            if (Valued.Contains(args[at]) && at + 1 < args.Length) options[args[at]] = args[++at];
            else if (Flags.Contains(args[at])) options[args[at]] = null;
            else if (args[at].StartsWith("--", StringComparison.Ordinal)) return null;
            else positional.Add(args[at]);
        }

        return positional.Count >= 2 ? new Arguments(positional, options) : null;
    }
}

/// <summary>One property value: a number, a curve row with its value, or a text.</summary>
sealed record Leaf(string Path, string Text, double? Number = null, IReadOnlyList<double>? Ranks = null, string? Row = null)
{
    public bool IsMissingRow { get; init; }

    public IEnumerable<double> Numbers => Ranks ?? (Number is { } number ? [number] : []);
}

/// <summary>A description text, with the tokens it declares.</summary>
sealed record TextHolder(string Asset, string Path, string Text, IReadOnlyList<(string Name, JsonElement Token)> Tokens);

/// <summary>An asset's properties or a table's row.</summary>
sealed record Source(string Asset, string Relation, IReadOnlyList<Leaf> Leaves)
{
    public bool Own { get; init; }
}

sealed record Candidate(string Asset, Leaf Leaf, int Score, IReadOnlyList<string> Reasons);

static class Text
{
    public static string Number(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    public static bool Near(double first, double second) => Math.Abs(first - second) < 1e-6;

    public static string Short(string value, int most = 400)
    {
        var flat = value.ReplaceLineEndings("\\n");
        return flat.Length > most ? flat[..most] + "..." : flat;
    }

    public static string Member(string value) => value[(value.LastIndexOf(':') + 1)..];

    public static string ClassName(string path)
    {
        var name = path[(path.LastIndexOfAny(['.', '/', ':']) + 1)..];
        if (name.StartsWith("Default__", StringComparison.Ordinal)) name = name["Default__".Length..];
        return name.EndsWith("_C", StringComparison.Ordinal) ? name[..^2] : name;
    }

    public static bool IsAssetPath(string value) =>
        value.Length > 2 && value[0] == '/' && !value.StartsWith("/Script/", StringComparison.Ordinal) &&
        value.IndexOf('/', 1) > 0 && !value.Contains(' ');

    /// <summary>Entries a name map has for the value: the value, and the value without a trailing _number.</summary>
    public static IEnumerable<string> Mapped(string value)
    {
        yield return value;
        if (Regex.Match(value, @"^(.+)_\d+$") is { Success: true } numbered) yield return numbered.Groups[1].Value;
    }

    public static Regex Word(string value) =>
        new($@"(?<![A-Za-z0-9_]){Regex.Escape(value)}(?:_C)?(?![A-Za-z0-9_])", RegexOptions.IgnoreCase);

    public static string[] Words(string value) =>
    [
        .. Regex.Matches(value, @"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+")
            .Select(match => match.Value.ToLowerInvariant())
            .Where(word => word.Length > 2 && word != "value")
            .Distinct(),
    ];

    public static bool Alike(string first, string second)
    {
        if (first == second) return true;

        var shared = 0;
        while (shared < first.Length && shared < second.Length && first[shared] == second[shared]) shared++;

        return shared >= 5;
    }

    public static IEnumerable<string> Tokens(string text) => DescriptionTokens.Tokens(text).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a printed text is the raw text with its tokens replaced or renamed.</summary>
    public static bool Prints(string raw, string printed)
    {
        raw = raw.ReplaceLineEndings("\n").Trim();
        printed = printed.ReplaceLineEndings("\n").Trim();

        if (raw == printed) return true;

        var literal = Regex.Split(raw, @"\{[^{}]*\}");
        if (literal.Length < 2 || literal.Sum(part => part.Trim().Length) < 10) return false;

        return Regex.IsMatch(printed, $"^{string.Join(".*?", literal.Select(Regex.Escape))}$", RegexOptions.Singleline);
    }
}

/// <summary>The mounted game, its asset registry and its package graph.</summary>
sealed class Game
{
    private static readonly string[] MagnitudeFields =
        ["ScalableFloatMagnitude", "AttributeBasedMagnitude", "CustomMagnitude", "SetByCallerMagnitude"];

    private readonly Dictionary<string, FAssetData[]> _byName;
    private readonly Dictionary<string, FAssetData> _byPrimary = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ulong, string> _byId = [];
    private readonly HashSet<string> _known;
    private readonly Lazy<Dictionary<string, List<string>>> _importers;
    private readonly Lazy<Dictionary<string, List<string>>> _namedIn;
    private readonly Lazy<Dictionary<string, (string Table, IReadOnlyList<CurveKey> Keys)>> _curveRows;
    private readonly Dictionary<string, IReadOnlyList<(string Function, string Listing)>> _listings =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, IReadOnlyList<Leaf>> _leaves = new(StringComparer.OrdinalIgnoreCase);

    public DefaultFileProvider Provider { get; }

    public FAssetData[] Assets { get; }

    public ConstantsTable Constants { get; }

    public string[] Packages { get; }

    public string[] Tables { get; }

    public int Unread { get; private set; }

    public Game(DefaultFileProvider provider)
    {
        if (provider.MappingsContainer is null)
        {
            throw new FileNotFoundException(
                "No mappings are loaded, so every package reads as nothing. Write them with the extractor's usmap command.");
        }

        Provider = provider;
        Assets = AssetRegistry.ReadAssets(provider);
        Constants = new ConstantsTable(provider);

        _known = Assets.Select(asset => asset.PackageName.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Packages = [.. _known];
        Tables =
        [
            .. Assets.Where(asset => asset.AssetClass.Text.EndsWith("DataTable", StringComparison.Ordinal))
                .Select(asset => asset.PackageName.Text)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];

        _byName = Assets.GroupBy(asset => asset.AssetName.Text, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);

        foreach (var asset in Assets)
        {
            if (AssetRegistry.TagValue(asset, "PrimaryAssetName") is { } primary) _byPrimary.TryAdd(primary, asset);
        }

        foreach (var package in Packages) _byId.TryAdd(FPackageId.FromName(package).id, package);

        _importers = new(Importers);
        _namedIn = new(NamedIn);
        _curveRows = new(CurveAssetRows);
    }

    /// <summary>Packages of the assets with the name, or the one a path names.</summary>
    public IReadOnlyList<string> Find(string name)
    {
        // Git Bash writes an argument that opens with / as a path under its own install.
        if (Regex.Match(name, @"^[A-Za-z]:/.*?/Git(/.+)$") is { Success: true } rewritten) name = rewritten.Groups[1].Value;

        if (name.StartsWith('/'))
        {
            var path = AbilityPresentationIndex.PackagePath(name);
            return _known.Contains(path) || Provider.TryLoadPackage(path, out _) ? [path] : [];
        }

        if (_byPrimary.TryGetValue(name, out var primary)) return [primary.PackageName.Text];

        var bare = name.EndsWith("_C", StringComparison.Ordinal) ? name[..^2] : name;

        return _byName.TryGetValue(bare, out var found) || _byName.TryGetValue(name, out found)
            ? [.. found.Where(asset => found.Length == 1 || asset.AssetClass.Text != "Texture2D").Select(asset => asset.PackageName.Text).Distinct(StringComparer.OrdinalIgnoreCase)]
            : [];
    }

    public IReadOnlyList<UObject> Exports(string package)
    {
        try
        {
            return Provider.TryLoadPackage(AbilityPresentationIndex.PackagePath(package), out var loaded) ? [.. loaded.GetExports()] : [];
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"{package} is unread: {exception.Message}");
            return [];
        }
    }

    public IReadOnlyList<UDataTable> Rows(string package) => [.. Exports(package).OfType<UDataTable>()];

    /// <summary>Properties of a package's exports. A path opens with its export's name, but for a class's defaults.</summary>
    public IReadOnlyList<Leaf> Leaves(string package)
    {
        if (_leaves.TryGetValue(package, out var held)) return held;

        return _leaves[package] =
        [
            .. Exports(package)
                .Where(export => export is not UStruct)
                .SelectMany(export => Flat(
                    UeJson.ToElement(export),
                    export.Name.StartsWith("Default__", StringComparison.Ordinal) || export is UDataTable or UCurveTable ? "" : export.Name)),
        ];
    }

    public IEnumerable<Leaf> Flat(JsonElement element, string path = "")
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                return Object(element, path);
            case JsonValueKind.Array:
                return element.EnumerateArray().SelectMany((item, at) =>
                    item.ValueKind == JsonValueKind.Object && item.EnumerateObject().Select(part => part.Name).SequenceEqual(["key", "value"])
                        ? Flat(item.GetProperty("value"), $"{path}[{Key(item.GetProperty("key"), at)}]")
                        : Flat(item, $"{path}[{at}]"));
            case JsonValueKind.Number:
                return [new Leaf(path, Text.Number(element.GetDouble()), Math.Round(element.GetDouble(), 7))];
            case JsonValueKind.String when element.GetString() is { Length: > 0 } text && text != "None":
                return [new Leaf(path, text)];
            case JsonValueKind.True:
                return [new Leaf(path, "true")];
            default:
                return [];
        }
    }

    private IEnumerable<Leaf> Object(JsonElement element, string path)
    {
        string Under(string name) => path.Length == 0 ? name : $"{path}.{name}";

        if (element.TryGetProperty("TokenStreamVersion", out _)) yield break;

        if (Property(element, "AttributeName") is { } attribute)
        {
            if (attribute.Length > 0) yield return new Leaf(path, attribute);
            yield break;
        }

        if (element.TryGetProperty("$rows", out var rows))
        {
            foreach (var row in rows.EnumerateObject())
            {
                foreach (var leaf in Flat(row.Value, $"[{row.Name}]")) yield return leaf;
            }

            yield break;
        }

        if (element.TryGetProperty("Curve", out var curve) && curve.ValueKind == JsonValueKind.Object)
        {
            var multiplier = element.TryGetProperty("Value", out var value) && value.ValueKind == JsonValueKind.Number
                ? Math.Round(value.GetDouble(), 7)
                : 1;

            yield return Property(curve, "RowName") is { } row && row != "None"
                ? Row(path, row, multiplier)
                : new Leaf(path, Text.Number(multiplier), multiplier);
            yield break;
        }

        if (Property(element, "RowName") is { } handle)
        {
            if (handle == "None") yield break;

            yield return Property(element, "DataTable") is { } table
                ? new Leaf(path, $"row {handle} of {table}")
                : Row(path, handle, 1);
            yield break;
        }

        var kept = Property(element, "MagnitudeCalculationType") is { } kind
            ? Text.Member(kind) switch
            {
                "ScalableFloat" => "ScalableFloatMagnitude",
                "AttributeBased" => "AttributeBasedMagnitude",
                "SetByCaller" => "SetByCallerMagnitude",
                _ => "CustomMagnitude",
            }
            : null;

        foreach (var property in element.EnumerateObject())
        {
            if (property.Name[0] == '$') continue;
            if (kept is not null && property.Name != kept && MagnitudeFields.Contains(property.Name)) continue;

            foreach (var leaf in Flat(property.Value, property.Name == "TagName" && path.Length > 0 ? path : Under(property.Name))) yield return leaf;
        }
    }

    public Leaf Row(string path, string row, double multiplier)
    {
        var scale = multiplier == 1 ? "" : $"{Text.Number(multiplier)} x ";
        var (record, tables) = Constants.Lookup(row);

        if (record is { } constant)
        {
            var ranks = constant.Values.OfType<double>().Select(value => Math.Round(value * multiplier, 7)).ToArray();
            var comment = constant.Comment is { Length: > 0 } noted ? $"; {noted}" : "";
            var others = tables.Length > 1 ? $"; {tables.Length} tables have the row" : "";

            return new Leaf(
                path,
                $"{scale}{row} = {string.Join(" / ", (ranks.Distinct().Count() > 1 ? ranks : ranks.Take(1)).Select(Text.Number))}" +
                $"  ({constant.File}{comment}{others})",
                constant.Value is { } first ? Math.Round(first * multiplier, 7) : null,
                ranks.Length > 1 ? ranks : null,
                row);
        }

        if (_curveRows.Value.TryGetValue(row, out var curve))
        {
            return new Leaf(
                path,
                $"{scale}{row} = {string.Join(", ", curve.Keys.Take(8).Select(key => $"{Text.Number(key.Value)} at {Text.Number(key.Time)}"))}  ({curve.Table})",
                curve.Keys.Count > 0 ? Math.Round(curve.Keys[0].Value * multiplier, 7) : null,
                curve.Keys.Count > 1 ? [.. curve.Keys.Select(key => Math.Round(key.Value * multiplier, 7))] : null,
                row);
        }

        return new Leaf(path, $"{scale}{row}, a row no constants CSV and no curve table has", Row: row) { IsMissingRow = true };
    }

    /// <summary>Rows sharing a missing row's scope, or the nearest scope the tables have.</summary>
    public IEnumerable<Leaf> Beside(string row)
    {
        for (var at = row.LastIndexOf('.'); at > 0; at = row.LastIndexOf('.', at - 1))
        {
            if (!Constants.IsNamespace(row[..at])) continue;

            foreach (var record in Constants.AllUnder(row[..at])) yield return Row("", record.Key, 1);
            yield break;
        }
    }

    private Dictionary<string, (string, IReadOnlyList<CurveKey>)> CurveAssetRows()
    {
        var found = new Dictionary<string, (string, IReadOnlyList<CurveKey>)>(StringComparer.OrdinalIgnoreCase);

        foreach (var asset in Assets.Where(asset => asset.AssetClass.Text.EndsWith("CurveTable", StringComparison.Ordinal)))
        {
            foreach (var table in Exports(asset.PackageName.Text).OfType<UCurveTable>())
            {
                foreach (var (name, row) in table.RowMap) found.TryAdd(name.Text, (asset.PackageName.Text, CurveRows.Keys(row)));
            }
        }

        return found;
    }

    private static string? Property(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Key(JsonElement key, int at) => key.ValueKind switch
    {
        JsonValueKind.String => key.GetString()!,
        JsonValueKind.Number => key.GetRawText(),
        JsonValueKind.Object when Property(key, "TagName") is { } tag => tag,
        _ => at.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>Blueprint functions of a package as pseudo-code.</summary>
    public IReadOnlyList<(string Function, string Listing)> Functions(string package)
    {
        if (_listings.TryGetValue(package, out var held)) return held;

        var exports = Exports(package);
        var classes = exports.OfType<UClass>().ToArray();
        var functions = exports.OfType<UStruct>().Where(body => body is not UClass && body.ScriptBytecode is { Length: > 0 }).ToArray();
        var entries = functions.Length == 0 ? [] : BlueprintsCommand.Entries(classes, functions);

        return _listings[package] =
            [.. functions.Select(function => (function.Name, BlueprintsCommand.Listing(package, classes, function, entries)))];
    }

    /// <summary>Package of a Blueprint class and of each Blueprint class it derives from.</summary>
    public IReadOnlyList<string> Chain(string package)
    {
        var path = AbilityPresentationIndex.PackagePath(package);
        var defaults = Exports(path).FirstOrDefault(export => export.Name.StartsWith("Default__", StringComparison.Ordinal));

        return defaults is null
            ? [path]
            :
            [
                path,
                .. ClassDefaults.Chain(defaults, Provider).Skip(1)
                    .Select(parent => parent.Class?.GetPathName())
                    .OfType<string>()
                    .Select(AbilityPresentationIndex.PackagePath),
            ];
    }

    private Dictionary<string, List<string>> Importers()
    {
        var importers = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var header in Provider.MountedVfs.OfType<IoStoreReader>().Select(reader => reader.ContainerHeader).OfType<FIoContainerHeader>())
        {
            for (var at = 0; at < header.PackageIds.Length && at < header.StoreEntries.Length; at++)
            {
                if (!_byId.TryGetValue(header.PackageIds[at].id, out var importer)) continue;

                foreach (var imported in header.StoreEntries[at].ImportedPackages)
                {
                    if (!_byId.TryGetValue(imported.id, out var name)) continue;
                    if (!importers.TryGetValue(name, out var list)) importers[name] = list = [];
                    list.Add(importer);
                }
            }
        }

        return importers;
    }

    /// <summary>The packages with each name in their name map.</summary>
    private Dictionary<string, List<string>> NamedIn()
    {
        var found = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        Parallel.ForEach(Packages, package =>
        {
            try
            {
                if (!Provider.TryLoadPackage(package, out var loaded)) throw new FileNotFoundException(package);

                var names = loaded.NameMap.Select(entry => entry.Name).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

                lock (found)
                {
                    foreach (var name in names)
                    {
                        if (!found.TryGetValue(name, out var list)) found[name] = list = [];
                        list.Add(package);
                    }
                }
            }
            catch (Exception)
            {
                lock (found) Unread++;
            }
        });

        return found;
    }

    /// <summary>Packages importing one of the packages, or with one of the names in their name map.</summary>
    public IReadOnlyList<string> Referring(IReadOnlyCollection<string> names, IReadOnlyCollection<string> packages)
    {
        var importing = packages.SelectMany(package => _importers.Value.GetValueOrDefault(package, []));

        return
        [
            .. importing.Concat(Naming([.. names, .. names.Select(name => name + "_C"), .. packages]))
                .Except(packages, StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase),
        ];
    }

    private IEnumerable<string> Naming(IEnumerable<string> names) =>
        names.SelectMany(Text.Mapped).SelectMany(name => _namedIn.Value.GetValueOrDefault(name, []));

    public bool Names(string package, params IEnumerable<string> names) => Naming(names).Contains(package, StringComparer.OrdinalIgnoreCase);

    /// <summary>Places a package has one of the names: a table row, a property, or a function.</summary>
    public IReadOnlyList<string> Places(string package, IReadOnlyCollection<string> names)
    {
        var words = names.Select(Text.Word).ToArray();

        bool Named(string text) => words.Any(word => word.IsMatch(text));

        return
        [
            .. Rows(package).SelectMany(table => table.RowMap.Keys).Where(key => Named(key.Text)).Select(key => $"row [{key.Text}]"),
            .. Leaves(package).Where(leaf => Named(leaf.Text)).Select(leaf => leaf.Path),
            .. Functions(package)
                .Where(function => Named(function.Listing[function.Listing.IndexOf("// function", StringComparison.Ordinal)..]))
                .Select(function => $"function {function.Function}"),
        ];
    }

    /// <summary>Data table rows under one of the keys, or with one of the names as a value.</summary>
    public IEnumerable<(string Asset, JsonElement Row, bool Keyed)> RowsNaming(IReadOnlyCollection<string> names)
    {
        var words = names.Select(Text.Word).ToArray();
        var keys = names.Concat(names.Select(name => name + "_C")).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var package in Naming(keys).Intersect(Tables, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var (key, row) in Rows(package).SelectMany(table => table.RowMap))
            {
                var element = UeJson.ToElement(row);
                var keyed = keys.Contains(key.Text) ||
                            element.EnumerateObject().Any(field => field.Value.ValueKind is JsonValueKind.String or JsonValueKind.Object &&
                                                                   Flat(field.Value).Take(2).ToArray() is [{ Text: var only }] && keys.Contains(only));

                if (keyed || Flat(element).Any(leaf => words.Any(word => word.IsMatch(leaf.Text)))) yield return ($"{package} [{key.Text}]", element, keyed);
            }
        }
    }

    /// <summary>Texts an element has, each with the tokens declared beside it.</summary>
    public static IEnumerable<TextHolder> Texts(string asset, JsonElement element, string path = "")
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object when Property(element, "Text") is { } text &&
                                           element.TryGetProperty("Tokens", out var tokens) && tokens.ValueKind == JsonValueKind.Array:
                return
                [
                    new TextHolder(
                        asset, path, text,
                        [.. tokens.EnumerateArray().Select(token => (Property(token, "TokenName") ?? "None", token.Clone()))]),
                ];
            case JsonValueKind.Object:
                return element.EnumerateObject().SelectMany(property =>
                    Texts(asset, property.Value, path.Length == 0 ? property.Name : $"{path}.{property.Name}"));
            case JsonValueKind.Array:
                return element.EnumerateArray().SelectMany((item, at) => Texts(asset, item, $"{path}[{at}]"));
            case JsonValueKind.String when element.GetString() is { } text && text.Contains(' ') && !path.Contains("Tags", StringComparison.Ordinal):
                return [new TextHolder(asset, path, text, [])];
            default:
                return [];
        }
    }
}

/// <summary>An export's documents.</summary>
sealed class Export(string file, string? previous)
{
    public string Location { get; } = file;

    public string? Previous { get; } = previous;

    public static Export Find(string? named, ExtractorOptions options)
    {
        var builds = Directory.Exists(options.ResolvedOutputDir)
            ? new DirectoryInfo(options.ResolvedOutputDir).GetDirectories("export-*")
                .Where(folder => File.Exists(Path.Combine(folder.FullName, "entities.jsonl")) &&
                                 File.Exists(Path.Combine(folder.FullName, "settings.json")))
                .OrderByDescending(Build)
                .ToArray()
            : [];

        var full = named is null ? null : Path.GetFullPath(named);
        var chosen = full is null
            ? builds.FirstOrDefault() is { } highest ? Path.Combine(highest.FullName, "entities.jsonl") : null
            : Directory.Exists(full) ? Path.Combine(full, "entities.jsonl") : full;

        // --export names an entities.jsonl or a folder with one. Any other file is refused before the read.
        if (chosen is null || !string.Equals(Path.GetFileName(chosen), "entities.jsonl", StringComparison.OrdinalIgnoreCase) || !File.Exists(chosen))
        {
            throw new FileNotFoundException(named is null
                ? $"{options.ResolvedOutputDir} has no export-<build> with entities.jsonl and settings.json."
                : $"{named} is neither an export folder nor an entities.jsonl.");
        }

        var build = Build(new FileInfo(chosen).Directory!);
        if (build < 0 && builds.Length > 0) build = Build(builds[0]);

        return new Export(
            chosen,
            builds.FirstOrDefault(folder => Build(folder) < build) is { } before ? Path.Combine(before.FullName, "entities.jsonl") : null);
    }

    private static long Build(DirectoryInfo folder) =>
        folder.Name.StartsWith("export-", StringComparison.Ordinal) && long.TryParse(folder.Name["export-".Length..], out var build) ? build : -1;

    public static IReadOnlyList<JsonElement> Read(string file, string slug, int id)
    {
        var opening = $"{{\"$type\":\"{slug}\",";
        var found = new List<JsonElement>();

        foreach (var record in File.ReadLines(file))
        {
            if (!record.StartsWith(opening, StringComparison.Ordinal) || !record.Contains($"\"id\":{id}", StringComparison.Ordinal)) continue;

            using var document = JsonDocument.Parse(record);
            if (document.RootElement.TryGetProperty("id", out var number) && number.GetInt32() == id) found.Add(document.RootElement.Clone());
        }

        return found;
    }

    /// <summary>Every text of a document, with the placeholders in scope there.</summary>
    public static IEnumerable<(string Path, string Text, IReadOnlyDictionary<string, JsonElement> Placeholders)> Texts(
        JsonElement element, IReadOnlyDictionary<string, JsonElement>? scope = null, string path = "")
    {
        scope ??= new Dictionary<string, JsonElement>();

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("placeholders", out var held) && held.ValueKind == JsonValueKind.Array)
                {
                    scope = held.EnumerateArray()
                        .Where(placeholder => placeholder.TryGetProperty("key", out _))
                        .GroupBy(placeholder => placeholder.GetProperty("key").GetString()!, StringComparer.Ordinal)
                        .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
                }

                return element.EnumerateObject()
                    .Where(property => property.Name != "placeholders")
                    .SelectMany(property => Texts(property.Value, scope, path.Length == 0 ? property.Name : $"{path}.{property.Name}"));
            case JsonValueKind.Array:
                return element.EnumerateArray().SelectMany((item, at) => Texts(item, scope, $"{path}[{at}]"));
            case JsonValueKind.String when element.GetString() is { } text && (text.Contains(' ') || text.Contains('{')):
                return [(path, text, scope)];
            default:
                return [];
        }
    }
}

/// <summary>Pseudo-code of a Blueprint function, with each local replaced by the expression assigned to it.</summary>
sealed partial class Body
{
    private const int MaxDepth = 8;
    private const int MaxLength = 900;

    private readonly List<(string At, string Statement)> _statements = [];
    private readonly HashSet<string> _returned = new(StringComparer.Ordinal);

    public Body(string listing)
    {
        foreach (var written in listing.ReplaceLineEndings("\n").Split('\n'))
        {
            if (Output().Match(written) is { Success: true } output) _returned.Add(output.Groups[1].Value);
            if (written.StartsWith("//", StringComparison.Ordinal) || written.Trim().Length == 0) continue;

            _statements.Add(Numbered().Match(written) is { Success: true } statement
                ? (statement.Groups[1].Value, statement.Groups[2].Value)
                : ("", written.Length > 8 ? written[8..] : written));
        }
    }

    /// <summary>The branches, and each statement assigning something other than a local.</summary>
    public IEnumerable<string> Results()
    {
        for (var at = 0; at < _statements.Count; at++)
        {
            var statement = _statements[at].Statement.Trim();
            var isAssignment = Assigned().Match(statement) is { Success: true } assigned &&
                               !(assigned.Groups[1].Value is var target && Temporary().Match(target) is { Success: true } local && local.Value == target);

            if (isAssignment || Flow().IsMatch(statement)) yield return Expanded(at);
        }
    }

    /// <summary>The calls filling an out parameter the results read.</summary>
    public IEnumerable<string> Filling(IReadOnlyCollection<string> results)
    {
        var read = results.SelectMany(result => Temporary().Matches(result)).Select(match => match.Value).ToHashSet(StringComparer.Ordinal);

        for (var at = 0; at < _statements.Count; at++)
        {
            var statement = _statements[at].Statement.Trim();

            if (read.Any(local => Regex.IsMatch(statement, $@"[(,]\s*{local}\s*[,)]")) && !results.Contains(Expanded(at))) yield return Expanded(at).Trim();
        }
    }

    public IEnumerable<(string At, string Expanded)> Where(Func<string, bool> matches)
    {
        for (var at = 0; at < _statements.Count; at++)
        {
            if (matches(_statements[at].Statement)) yield return (_statements[at].At, Expanded(at).Trim());
        }
    }

    private string Expanded(int at)
    {
        var statement = _statements[at].Statement;
        var equals = Flow().IsMatch(statement.Trim()) ? -1 : statement.IndexOf(" = ", StringComparison.Ordinal);
        var (head, tail) = equals < 0 ? ("", statement) : (statement[..(equals + 3)], statement[(equals + 3)..]);

        for (var depth = 0; depth < MaxDepth && tail.Length < MaxLength; depth++)
        {
            var next = Temporary().Replace(tail, local => Assignment(local.Value, at) ?? local.Value);

            if (next == tail) break;
            tail = next;
        }

        return head + (tail.Length > MaxLength ? tail[..MaxLength] + "..." : tail);
    }

    private string? Assignment(string local, int before)
    {
        for (var at = before - 1; at >= 0; at--)
        {
            if (Assigned().Match(_statements[at].Statement.Trim()) is { Success: true } assigned && assigned.Groups[1].Value == local)
            {
                return assigned.Groups[2].Value;
            }
        }

        return null;
    }

    [GeneratedRegex(@"^// (?:return|out) (.+?) : ")]
    private static partial Regex Output();

    [GeneratedRegex(@"^\s*(\d+)  (.*)$")]
    private static partial Regex Numbered();

    [GeneratedRegex(@"^(.+?) = (.+)$")]
    private static partial Regex Assigned();

    [GeneratedRegex(@"^(if |\}|jump|goto|return|sequence|L\d+:|pop)")]
    private static partial Regex Flow();

    [GeneratedRegex(@"\b(?:CallFunc|K2Node|Temp)_\w+")]
    private static partial Regex Temporary();
}

static class Dump
{
    public static int Asset(Game game, string name, string? function, string? row, bool raw)
    {
        if (name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            var files = game.Provider.Files.Values.Where(file => file.Path.EndsWith(name, StringComparison.OrdinalIgnoreCase)).ToArray();

            foreach (var file in files)
            {
                Console.WriteLine(file.Path);
                Console.WriteLine(Encoding.UTF8.GetString(file.Read()));
            }

            return files.Length > 0 ? 0 : Absent(game, name);
        }

        var packages = game.Find(name);
        if (packages.Count == 0) return Absent(game, name);

        var found = false;
        foreach (var package in packages) found |= Package(game, package, function, row, raw);

        if (!found) Console.Error.WriteLine($"{name} has no {(function is null ? $"row {row}" : $"function {function}")}.");

        return found ? 0 : 1;
    }

    private static bool Package(Game game, string package, string? function, string? row, bool raw)
    {
        Console.WriteLine(package);

        var exports = game.Exports(package);
        var found = function is null && row is null;

        foreach (var owner in exports.OfType<UClass>()) Console.WriteLine($"  class {owner.Name} : {KismetPrinter.Object(owner.SuperStruct)}");

        foreach (var export in exports.Where(export => function is null && export is not UStruct))
        {
            var element = UeJson.ToElement(export);

            if (raw && row is null)
            {
                Console.WriteLine(JsonSerializer.Serialize(element, new JsonSerializerOptions { WriteIndented = true }));
                continue;
            }

            var leaves = game.Flat(element)
                .Where(leaf => row is null || leaf.Path.StartsWith($"[{row}]", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            if (leaves.Length == 0 && row is not null) continue;

            found = true;
            Console.WriteLine($"  {export.ExportType} {export.Name}");

            if (raw && UeJson.RowsOf(export) is { } rows)
            {
                foreach (var (key, held) in rows.Where(pair => pair.Key.Text.Equals(row, StringComparison.OrdinalIgnoreCase)))
                {
                    Console.WriteLine(JsonSerializer.Serialize(UeJson.ToElement(held), new JsonSerializerOptions { WriteIndented = true }));
                }

                continue;
            }

            foreach (var leaf in leaves) Console.WriteLine($"    {leaf.Path} = {Text.Short(leaf.Text, 2000)}");
        }

        if (row is not null) return found;

        var listings = game.Functions(package);

        foreach (var (_, listing) in listings.Where(listing => listing.Function.Equals(function, StringComparison.OrdinalIgnoreCase)))
        {
            found = true;
            Console.WriteLine(listing);
        }

        if (function is null || !found)
        {
            Console.WriteLine($"  functions: {(listings.Count == 0 ? "none" : string.Join(", ", listings.Select(listing => listing.Function)))}");
        }

        return found;
    }

    public static int References(Game game, string name)
    {
        var packages = game.Find(name);
        string[] names = packages.Count > 0 ? [.. packages.Select(Text.ClassName).Distinct(StringComparer.OrdinalIgnoreCase)] : [name];
        var referring = game.Referring(names, packages);

        foreach (var package in referring)
        {
            var places = game.Places(package, names);

            Console.WriteLine(package);
            foreach (var place in places.Take(12)) Console.WriteLine($"    {place}");
            if (places.Count == 0) Console.WriteLine("    in the package's imports or name map, and in no property or function");
            if (places.Count > 12) Console.WriteLine($"    and {places.Count - 12} more");
        }

        Console.WriteLine($"{referring.Count} of {game.Packages.Length} packages refer to {name}. {game.Unread} packages are unread.");
        return referring.Count > 0 ? 0 : 1;
    }

    private static int Absent(Game game, string name)
    {
        var bare = Text.ClassName(name);
        var near = game.Assets.Select(asset => asset.AssetName.Text)
            .Where(asset => asset.Contains(bare, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(15)
            .ToArray();

        Console.Error.WriteLine($"No asset is named {name}." + (near.Length > 0 ? $" Names containing it: {string.Join(", ", near)}." : ""));
        return 1;
    }
}

sealed class Trace(Game game, Export export, Arguments line, int id)
{
    private const int MostCandidates = 10;
    private const int MostReferring = 25;
    private const int MostRead = 40;
    private const int MostLines = 40;

    private static readonly string[] TextFunctions =
        ["ResolveDynamicTextFloat", "ResolveDynamicTextFloatRange", "GetDynamicTooltipData", "CalculateBaseMagnitude"];

    private static readonly Regex Cosmetic = new(
        "ImageSize|Color|Icon|Montage|Sound|Audio|InputID|LevelScalableFloat|Transform|Rotation|Offset|Socket|Tint|Cue|Widget|MinLevel|MaxLevel|DetailedDescription",
        RegexOptions.IgnoreCase);

    private static readonly string[] Values = ["value", "coefficient", "text", "valueByHero", "ranks", "bracket"];

    private readonly string _slug = line.Positional[0].ToLowerInvariant();
    private readonly int _id = id;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly bool _all = line.Has("--all");
    private readonly List<Source> _sources = [];
    private readonly HashSet<string> _read = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _close = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _strongest = new(StringComparer.OrdinalIgnoreCase);

    private EntityResolver? _resolver;
    private string _name = "";
    private IReadOnlyList<string> _names = [];
    private IReadOnlyList<string> _packages = [];
    private IReadOnlyList<string> _referring = [];
    private (string Asset, JsonElement Row, bool Keyed)[] _rows = [];
    private IReadOnlyList<(string Path, string Text, IReadOnlyDictionary<string, JsonElement> Placeholders)> _printed = [];
    private IReadOnlyDictionary<string, JsonElement> _placeholders = new Dictionary<string, JsonElement>();
    private string _before = "";
    private string? _unassigned;
    private int _functionsRead;

    public int Run()
    {
        var tags = CsvTables.Current(CsvTables.ReadTags(game.Provider).ToArray()).Where(tag => tag.NetId == _id).ToArray();
        var records = Export.Read(export.Location, _slug, _id);

        if (tags.Length == 0)
        {
            Console.Error.WriteLine($"No tag table of the installed build has the id {_id}" +
                (records.Count > 0 ? $", and {export.Location} has {_slug} {_id}. The install and the export are of different builds." : "."));
            return 1;
        }

        var (tag, live, raised) = Tagged(tags);

        if (tag is not { } found)
        {
            Console.Error.WriteLine(
                $"No {_slug} has the id {_id}. The id is of {string.Join(", ", tags.Select(other => $"{other.Table} {other.Name}"))}.");
            return 1;
        }

        _name = found.Name;
        _packages = game.Find(_name);
        _names = [.. _packages.Select(Text.ClassName).Prepend(_name).Distinct(StringComparer.OrdinalIgnoreCase)];
        _rows = [.. game.RowsNaming(_names)];
        _referring = game.Referring(_names, _packages);
        _printed = [.. records.SelectMany(record => Export.Texts(record))];
        _placeholders = _printed
            .SelectMany(text => text.Placeholders)
            .GroupBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Value, StringComparer.OrdinalIgnoreCase);

        Console.WriteLine($"{_slug} {_id}  {_name}  (tag table {found.Table})");
        Console.WriteLine($"export  {export.Location}");
        if (records.Count == 0) Console.WriteLine($"        no document of type {_slug} and id {_id}");

        foreach (var record in records.Where(record => record.TryGetProperty("name", out _))) Console.WriteLine($"name    {record.GetProperty("name")}");

        foreach (var package in _packages) Console.WriteLine($"asset   {package}");
        if (_packages.Count == 0) Console.WriteLine("asset   none named for the entity. Its data is in table rows.");

        var holders = Presentation();
        Before();

        var names = Wanted(holders);
        if (names is null) return 1;

        Gather();
        Section("Tokens");

        if (names.Length == 0) Console.WriteLine("  none in the export's texts or the assets' texts");
        if (raised.Count > 0) Console.WriteLine($"  extractor counters the entity raised: {string.Join(", ", raised)}");

        var unresolved = names
            .Where(name => !Token(
                name,
                [
                    .. holders.SelectMany(holder => holder.Tokens
                        .Where(token => token.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                        .Select(token => (token.Token, holder))),
                ],
                live))
            .ToArray();

        Related();

        Section("Summary");
        Console.WriteLine(unresolved.Length == 0
            ? $"  {names.Length} tokens, every one with a value in the export"
            : $"  {names.Length} tokens, {unresolved.Length} without a value in the export: {string.Join(", ", unresolved.Select(name => $"{{{name}}}"))}");
        foreach (var name in unresolved)
        {
            Console.WriteLine($"    {{{name}}} {_strongest.GetValueOrDefault(name, "no candidate")}");
        }

        Console.WriteLine(
            $"  read: {_sources.Count} assets, rows and constants scopes; {_functionsRead} Blueprint functions; {game.Tables.Length} data tables and " +
            $"{game.Packages.Length} package name maps for the entity's name, {game.Unread} unread");
        Console.WriteLine(
            "  not read: native code in the shipping executable, .ini files, actors placed in maps, constructor defaults a cooked asset omits");
        Console.WriteLine($"  {_clock.Elapsed.TotalSeconds:F0} s");

        return 0;
    }

    private string[]? Wanted(IReadOnlyList<TextHolder> holders)
    {
        var names = _printed.SelectMany(text => Text.Tokens(text.Text))
            .Concat(_placeholders.Keys)
            .Concat(holders.Where(holder => Reads(holder) is not null).SelectMany(holder => Text.Tokens(holder.Text)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (names.Length == 0) names = [.. holders.SelectMany(holder => Text.Tokens(holder.Text)).Distinct(StringComparer.OrdinalIgnoreCase)];

        if (line.Option("--token")?.Trim('{', '}') is not { } only) return names;
        if (names.Contains(only, StringComparer.OrdinalIgnoreCase)) return [only];

        Console.Error.WriteLine($"No text of {_slug} {_id} has the token {only}. Tokens: {(names.Length > 0 ? string.Join(", ", names) : "none")}.");
        return null;
    }

    /// <summary>
    /// The tag the extractor resolves to the type, the entities it resolves it to, and the extractor's counters that rose.
    /// </summary>
    private (TagRecord? Tag, IReadOnlyList<Entity> Live, IReadOnlyList<string> Raised) Tagged(TagRecord[] tags)
    {
        try
        {
            _resolver = new EntityResolver(game.Provider);
        }
        catch (Exception exception)
        {
            var named = _slug.Replace("-", "");
            var guessed = tags.OrderByDescending(tag => tag.Table.Contains(named, StringComparison.OrdinalIgnoreCase)).First();

            Console.Error.WriteLine($"The extractor's readers fail on this build: {exception.Message}");
            Console.Error.WriteLine(
                $"The type is unchecked. The id is of {string.Join(", ", tags.Select(tag => $"{tag.Table} {tag.Name}"))}, and {guessed.Table} is traced.");

            return (guessed, [], []);
        }

        EntityTypes.TryParse(_slug, out var wanted);

        foreach (var tag in tags)
        {
            var before = Counters(_resolver);
            IReadOnlyList<Entity> entities;

            try
            {
                entities = [.. _resolver.Resolve(tag, null).Where(entity => entity.Type == wanted)];
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"The extractor fails on {tag.Table} {tag.Name}: {exception.Message}");
                continue;
            }

            if (entities.Count == 0) continue;

            return (
                tag,
                entities,
                [
                    .. Counters(_resolver)
                        .Where(counter => counter.Value > before[counter.Key])
                        .Select(counter => $"{counter.Key} +{counter.Value - before[counter.Key]}"),
                ]);
        }

        return (null, [], []);
    }

    private static Dictionary<string, int> Counters(EntityResolver resolver) =>
        typeof(EntityResolver).GetProperties()
            .Where(property => property.PropertyType == typeof(int) && property.GetIndexParameters().Length == 0)
            .ToDictionary(property => property.Name, property => (int)property.GetValue(resolver)!);

    /// <summary>The export's path of the text a raw text prints as, or null.</summary>
    private string? Reads(TextHolder holder) =>
        _printed.Where(printed => Text.Prints(holder.Text, printed.Text)).Select(printed => printed.Path).FirstOrDefault();

    private List<TextHolder> Presentation()
    {
        Section("Presentation");

        var holders = _packages
            .SelectMany(game.Chain)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(package => game.Exports(package)
                .Where(held => held is not UStruct and not UDataTable)
                .SelectMany(held => Game.Texts(package, UeJson.ToElement(held), held.Name)))
            .Concat(_rows.SelectMany(row => Game.Texts(row.Asset, row.Row)))
            .Where(holder => holder.Tokens.Count > 0 || holder.Text.Contains('{') || Reads(holder)?.EndsWith("name", StringComparison.OrdinalIgnoreCase) is false)
            .ToList();

        var isRead = holders.Any(holder => Reads(holder) is not null);
        var undeclaredAnywhere = _printed.SelectMany(text => Text.Tokens(text.Text))
            .Where(name => !holders.Any(holder => holder.Tokens.Any(token => token.Name.Equals(name, StringComparison.OrdinalIgnoreCase))))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!isRead || undeclaredAnywhere.Count > 0)
        {
            var known = holders.Select(holder => holder.Asset).ToHashSet(StringComparer.OrdinalIgnoreCase);

            holders.AddRange(game.Tables
                .SelectMany(package => game.Rows(package).SelectMany(table => table.RowMap).Select(row => (Asset: $"{package} [{row.Key.Text}]", Row: row.Value)))
                .Where(row => !known.Contains(row.Asset))
                .SelectMany(row => Game.Texts(row.Asset, UeJson.ToElement(row.Row)))
                .Where(holder => holder.Text.Contains('{') && Reads(holder) is not null)
                .Where(holder => !isRead || holder.Tokens.Any(token => undeclaredAnywhere.Contains(token.Name))));
        }

        foreach (var holder in holders.OrderBy(holder => Reads(holder) is null))
        {
            var undeclared = Text.Tokens(holder.Text).Where(name => !holder.Tokens.Any(token => token.Name.Equals(name, StringComparison.OrdinalIgnoreCase))).ToArray();

            Console.WriteLine($"  {holder.Asset}  {holder.Path}");
            Console.WriteLine($"    \"{Text.Short(holder.Text)}\"");
            if (Reads(holder) is { } path) Console.WriteLine($"    the export's {path}");
            if (holder.Tokens.Count > 0) Console.WriteLine($"    declares: {string.Join(", ", holder.Tokens.Select(token => token.Name))}");
            if (undeclared.Length > 0) Console.WriteLine($"    undeclared: {string.Join(", ", undeclared)}");
        }

        foreach (var (path, text, _) in _printed.Where(text => text.Text.Contains('{') && !holders.Any(holder => Text.Prints(holder.Text, text.Text))))
        {
            Console.WriteLine($"  the export's {path} is in no asset of the entity and no data table: \"{Text.Short(text)}\"");
        }

        if (holders.Count == 0) Console.WriteLine("  no asset or row of the entity has the export's text, or a text with a token");

        foreach (var row in _rows.Where(row => holders.Any(holder => holder.Asset == row.Asset && Reads(holder) is not null)))
        {
            Console.WriteLine($"  rest of {row.Asset}:");

            foreach (var leaf in game.Flat(row.Row).Where(leaf => !leaf.Path.Contains("Tokens[", StringComparison.Ordinal) && !Cosmetic.IsMatch(leaf.Path)).Take(MostLines))
            {
                Console.WriteLine($"    {leaf.Path} = {Text.Short(leaf.Text, 160)}");
            }
        }

        return holders;
    }

    private void Before()
    {
        if (export.Previous is not { } file) return;

        foreach (var record in Export.Read(file, _slug, _id))
        {
            if (!record.TryGetProperty("description", out var description) || description.GetString() is not { } text) continue;
            if (_printed.Any(printed => printed.Text == text)) continue;

            _before += " " + Regex.Replace(Regex.Replace(text, @"\{[^{}]*\}", " "), "<[^<>]*>", " ");

            Section($"Description in {new FileInfo(file).Directory!.Name}");
            Console.WriteLine($"  \"{Text.Short(text)}\"");
            if (record.TryGetProperty("placeholders", out var held)) Console.WriteLine($"  placeholders: {Text.Short(held.GetRawText())}");
        }
    }

    private void Gather()
    {
        foreach (var package in _packages)
        {
            var chain = game.Chain(package);

            Read(chain[0], "the entity's asset", own: true);
            foreach (var parent in chain.Skip(1)) Read(parent, "a parent class", own: true);
        }

        foreach (var row in _rows)
        {
            if (_read.Add(row.Asset)) _sources.Add(new Source(row.Asset, row.Keyed ? "the entity's row" : "a row naming the entity", [.. game.Flat(row.Row)]) { Own = row.Keyed });
        }

        var own = _sources.Where(source => source.Own).SelectMany(source => source.Leaves).ToArray();

        foreach (var path in own.Where(leaf => leaf.Path.Contains("CalculationClass", StringComparison.Ordinal) && Text.IsAssetPath(leaf.Text)).Select(leaf => leaf.Text))
        {
            Read(path, "a calculation class of the entity", own: true);
        }

        if (_resolver?.Owners.ApplierOf(_name) is { Length: > 0 } applier)
        {
            foreach (var package in game.Find(applier)) Read(package, "the ability applying the entity");
        }

        foreach (var package in _referring.Where(IsGameplay).Take(MostRead)) Read(package, "an asset referring to the entity");

        foreach (var path in own.Select(leaf => leaf.Text).Where(Text.IsAssetPath).Select(AbilityPresentationIndex.PackagePath)
                     .Where(IsGameplay).Distinct(StringComparer.OrdinalIgnoreCase).Take(MostRead))
        {
            Read(path, "an asset the entity refers to");
        }

        var scopes = own.Select(leaf => leaf.Row).OfType<string>()
            .Where(row => row.Contains('.'))
            .Select(row => row[..row.LastIndexOf('.')])
            .Append(TuningNamespace.For(_name, game.Constants))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var scope in scopes)
        {
            var leaves = game.Constants.AllUnder(scope).Select(record => game.Row(record.Key, record.Key, 1)).ToArray();
            if (leaves.Length > 0 && _read.Add($"constants {scope}")) _sources.Add(new Source($"constants {scope}.*", "constants beside the entity's rows", leaves));
        }
    }

    private static bool IsGameplay(string package) => Regex.IsMatch(Text.ClassName(package), "^(GA|GE|CA|CAA|GMMC|MMC|BP|AC|BPFL)_");

    private void Read(string package, string relation, bool own = false)
    {
        package = AbilityPresentationIndex.PackagePath(package);
        if (_read.Add(package)) _sources.Add(new Source(package, relation, game.Leaves(package)) { Own = own });
    }

    /// <summary>Prints a token's evidence. The result is whether the export has a value for it.</summary>
    private bool Token(string name, IReadOnlyList<(JsonElement Token, TextHolder Holder)> declarations, IReadOnlyList<Entity> live)
    {
        var hasPlaceholder = _placeholders.TryGetValue(name, out var placeholder);
        var written = _printed.Any(text => Text.Tokens(text.Text).Contains(name, StringComparer.OrdinalIgnoreCase));
        var value = hasPlaceholder ? Values.Where(field => placeholder.TryGetProperty(field, out _)).ToArray() : [];
        var resolved = value.Length > 0 || !written;

        Console.WriteLine();
        Console.WriteLine($"  {{{name}}}");
        Console.WriteLine($"    export: {(value.Length > 0 ? string.Join(", ", value.Select(field => $"{field} {placeholder.GetProperty(field).GetRawText()}"))
            : !written ? "in no text of the document"
            : hasPlaceholder ? $"NO VALUE in {placeholder.GetRawText()}"
            : "NO VALUE and no placeholder")}");

        if (live.Select(entity => entity.Placeholders?.FirstOrDefault(pair => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value)
                .FirstOrDefault(held => held is not null) is { } now)
        {
            Console.WriteLine($"    extractor in this checkout: {Text.Short(JsonSerializer.Serialize(now, new JsonSerializerOptions
            {
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            }))}");
        }

        var declared = new List<Leaf>();

        foreach (var (token, holder) in declarations.DistinctBy(declaration => declaration.Token.GetRawText()))
        {
            var fields = game.Flat(token).Where(leaf => leaf.Path != "TokenName" && leaf is not { Number: 0, Row: null } && !IsUnset(leaf)).ToArray();
            declared.AddRange(fields);

            Console.WriteLine($"    declared in {holder.Asset} {holder.Path}:");
            foreach (var leaf in fields) Console.WriteLine($"      {leaf.Path} = {Text.Short(leaf.Text)}");
        }

        if (declarations.Count == 0) Console.WriteLine("    declared in no text read");

        if (resolved && !_all && line.Option("--token") is null)
        {
            if (value.Length > 0) Matching(placeholder);
        }
        else
        {
            Evidence(name, declared);
        }

        return resolved;
    }

    /// <summary>Whether a token's field is at the default every token has.</summary>
    private static bool IsUnset(Leaf leaf) => (leaf.Path, Text.Member(leaf.Text)) switch
    {
        ("ModifierOp", "Additive") or ("Magnitude.MagnitudeCalculationType", "ScalableFloat") => true,
        var (path, _) => path.Contains("AttributeBasedMagnitude", StringComparison.Ordinal) && leaf.Number is 1,
    };

    private void Matching(JsonElement placeholder)
    {
        foreach (var field in (string[])["value", "coefficient"])
        {
            if (!placeholder.TryGetProperty(field, out var number) || number.ValueKind != JsonValueKind.Number) continue;

            foreach (var (asset, leaf) in _sources.OrderBy(source => !source.Own)
                         .SelectMany(source => source.Leaves.Select(leaf => (source.Asset, leaf)))
                         .Where(pair => !Cosmetic.IsMatch(pair.leaf.Path) && pair.leaf.Numbers.Any(held => Text.Near(held, number.GetDouble())))
                         .OrderBy(pair => pair.leaf.Row is null)
                         .Take(3))
            {
                Console.WriteLine($"    same number: {asset}  {leaf.Path} = {Text.Short(leaf.Text)}");
            }
        }
    }

    private void Evidence(string name, IReadOnlyList<Leaf> declaration)
    {
        string? Field(string path) => declaration.FirstOrDefault(leaf => leaf.Path == path)?.Text;

        var type = Field("Type") is { } member ? Text.Member(member) : null;
        var attribute = Field("Attribute");
        var calculation = type is "PresetCalculation" && Field("Calculation") is { } preset ? Text.Member(preset) : null;
        var named = new List<string>();

        void Name(string path, string relation)
        {
            foreach (var package in game.Chain(path).Where(package => !named.Contains(package, StringComparer.OrdinalIgnoreCase)))
            {
                named.Add(package);
                Read(package, relation);
            }
        }

        foreach (var leaf in declaration.Where(leaf => Text.IsAssetPath(leaf.Text))) Name(leaf.Text, "named by the token");

        foreach (var leaf in declaration.Where(leaf => leaf.Text.StartsWith("row ", StringComparison.Ordinal)))
        {
            if (leaf.Text["row ".Length..].Split(" of ") is not [var row, var table]) continue;

            Console.WriteLine($"    the token's row, {table} [{row}]:");

            // A composite table has its rows in the tables it is made of.
            var rows = game.Find(table).Concat(game.Tables.Where(package => game.Rows(package).Any(held => held.RowMap.Keys.Any(key => key.Text.Equals(row, StringComparison.OrdinalIgnoreCase)))))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .SelectMany(game.Leaves)
                .Where(held => held.Path.StartsWith($"[{row}]", StringComparison.OrdinalIgnoreCase) && held is not { Number: 0, Row: null })
                .ToArray();

            if (rows.Length == 0) Console.WriteLine("      no data table has the row");

            foreach (var held in rows)
            {
                Console.WriteLine($"      {held.Path} = {Text.Short(held.Text)}");
                if (Text.IsAssetPath(held.Text) && IsGameplay(AbilityPresentationIndex.PackagePath(held.Text))) Name(held.Text, "named by the token's row");
            }
        }

        foreach (var missing in declaration.Where(leaf => leaf.IsMissingRow))
        {
            Console.WriteLine($"    {missing.Path}: {missing.Text}. Rows beside it:");
            foreach (var leaf in game.Beside(missing.Row!).OrderByDescending(leaf => Shared(missing.Row!, leaf.Row!)).Take(8)) Console.WriteLine($"      {leaf.Text}");
        }

        foreach (var source in _sources.Where(source => source.Own))
        {
            foreach (var parent in Keyed(name, source))
            {
                var beside = source.Leaves.Where(leaf => Parent(leaf.Path) == parent && leaf is not { Number: 0, Row: null }).ToArray();

                Console.WriteLine($"    a property of {source.Asset} reads {name}. Beside it:");
                foreach (var leaf in beside) Console.WriteLine($"      {leaf.Path} = {Text.Short(leaf.Text)}{Shipped(leaf.Text)}");

                _strongest.TryAdd(name, $"format argument: {source.Asset}  {string.Join(", ", beside.Select(leaf => $"{leaf.Path} = {leaf.Text}{Shipped(leaf.Text)}"))}");
            }
        }

        var (code, whole) = ("", "");

        if (named.Count > 0 || type is null or "AbilityDynamicTextFloat" or "ModMagnitudeCalc" or "CustomSourceFunction")
        {
            (code, whole) = Functions(
                named.Count > 0 ? named : [.. _packages.SelectMany(game.Chain)],
                [.. TextFunctions.Append(Field("CustomSourceFunction")).OfType<string>()],
                Field("AbilityDynamicTextFloatIdentifier") ?? (type == "AbilityDynamicTextFloat" ? "0" : null));
        }

        if (calculation is "DisplayName" || Field("CustomSourceFunction")?.Contains("Name", StringComparison.Ordinal) is true) Printed(name, named);

        // A function that reads an attribute by name reads that one and not the declaration's.
        var attributes = Regex.Matches(code, @"GameplayAttribute\{""(\w+)""").Select(match => match.Groups[1].Value).Distinct().ToList();
        if (attribute is not null && !attributes.Contains(attribute)) attributes.Add(attribute);

        _unassigned = null;
        code += '\n' + string.Join('\n', Assigned(attributes, named));

        var candidates = Candidates(name, declaration, attributes, calculation, named, code, whole);
        var shown = _all ? candidates : [.. candidates.Where(candidate => candidate.Score >= 3).Take(MostCandidates)];

        if (candidates.FirstOrDefault(candidate => candidate.Score >= 3) is { } strongest)
        {
            _strongest.TryAdd(name, $"strongest candidate: {strongest.Asset}  {Shown(strongest.Leaf)}");
        }
        else if (_unassigned is { } unassigned) _strongest.TryAdd(name, unassigned);

        Console.WriteLine(shown.Count > 0 ? "    candidates, strongest first:" : "    no candidate in the assets read");

        foreach (var candidate in shown)
        {
            Console.WriteLine($"      {candidate.Score,2}  {candidate.Asset}");
            Console.WriteLine($"          {Shown(candidate.Leaf)}");
            Console.WriteLine($"          {string.Join("; ", candidate.Reasons)}");
        }

        if (candidates.Count > shown.Count) Console.WriteLine($"      {candidates.Count - shown.Count} weaker candidates under --all");
    }

    /// <summary>Prints the results of each function, and of the functions it calls in its own package.</summary>
    private (string Results, string Whole) Functions(IReadOnlyList<string> packages, IReadOnlyList<string> wanted, string? identifier)
    {
        var code = new List<string>();
        var whole = new List<string>();

        foreach (var package in packages.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var bodies = game.Functions(package).Where(body => wanted.Contains(body.Function, StringComparer.OrdinalIgnoreCase)).ToList();

            for (var at = 0; at < bodies.Count; at++)
            {
                var (function, listing) = bodies[at];
                var body = new Body(listing);
                var results = body.Results().ToArray();
                var filling = body.Filling(results).Distinct().ToArray();

                bodies.AddRange(game.Functions(package).Where(called =>
                    !bodies.Any(read => read.Function == called.Function) &&
                    Regex.IsMatch(listing, $@"(?<![A-Za-z0-9_:]){Regex.Escape(called.Function)}\(")));

                _functionsRead++;
                code.AddRange([.. results, .. filling]);
                whole.Add(listing);

                Console.WriteLine($"    {package}  function {function}{(identifier is null || !wanted.Contains(function, StringComparer.OrdinalIgnoreCase) ? "" : $", identifier {identifier}")}:");
                foreach (var result in results.Take(_all ? int.MaxValue : MostLines)) Console.WriteLine($"      {Text.Short(result.TrimEnd(), 700)}");
                if (results.Length > MostLines && !_all) Console.WriteLine($"      {results.Length - MostLines} more lines: trace asset {package} --function \"{function}\"");
                foreach (var call in filling.Take(MostCandidates)) Console.WriteLine($"      from {Text.Short(call, 700)}");
                Defaults(package, string.Join('\n', [.. results, .. filling]));
            }
        }

        return (string.Join('\n', code), string.Join('\n', whole));
    }

    /// <summary>Prints the name each asset has in the game.</summary>
    private void Printed(string token, IReadOnlyList<string> packages)
    {
        foreach (var package in packages)
        {
            var defaults = game.Exports(package).FirstOrDefault(held => held.Name.StartsWith("Default__", StringComparison.Ordinal));
            var row = _resolver?.Presentation.Find(Text.ClassName(package));
            var shown = Display.From(row?.Row ?? (IPropertyHolder?)EffectUiData.Find(defaults), defaults).Name;

            if (shown is not null) _strongest.TryAdd(token, $"name of {package}: \"{shown}\"");
            Console.WriteLine($"    name of {package}: {(shown is null ? "none" : $"\"{shown}\"")}{(row is null ? "" : $"  ({row.Table} [{row.RowName}])")}");
        }
    }

    private static string Shown(Leaf leaf) => leaf.Path == leaf.Row ? Text.Short(leaf.Text) : $"{leaf.Path} = {Text.Short(leaf.Text)}";

    private static int Shared(string first, string second) =>
        Text.Words(first).Count(word => Text.Words(second).Any(other => Text.Alike(word, other)));

    /// <summary>Prints each assignment of the set-by-caller magnitudes the modifiers read.</summary>
    private List<string> Assigned(IReadOnlyList<string> attributes, IReadOnlyList<string> named)
    {
        var found = new List<string>();

        foreach (var effect in _sources.Where(source => source.Own || named.Contains(source.Asset, StringComparer.OrdinalIgnoreCase)).ToArray())
        {
            var tags = effect.Leaves
                .Where(leaf => leaf.Path.Contains("SetByCallerMagnitude", StringComparison.Ordinal) && leaf.Text.Contains('.'))
                .Where(leaf => attributes.Count == 0 || Scope(leaf.Path) is not { } scope ||
                               effect.Leaves.Any(other => attributes.Contains(other.Text, StringComparer.OrdinalIgnoreCase) && Scope(other.Path) == scope))
                .GroupBy(leaf => leaf.Text);

            foreach (var tag in tags)
            {
                Console.WriteLine($"    set by caller {tag.Key}: {effect.Asset}  {string.Join(", ", tag.Select(leaf => leaf.Path))}");
                found.AddRange(Assignments(effect.Asset, tag.Key, named));
            }
        }

        return found;
    }

    private List<string> Assignments(string effect, string tag, IReadOnlyList<string> named)
    {
        var found = new List<string>();
        var effectName = Text.ClassName(effect);
        var naming = _packages.Contains(effect, StringComparer.OrdinalIgnoreCase) ? _referring : game.Referring([effectName], [effect]);
        var setters = naming.Append(effect).Concat(named)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(package => game.Functions(package).Count > 0 && game.Names(package, tag))
            .ToArray();

        static bool Holds(string statement, IEnumerable<string> properties) =>
            properties.Any(property => statement.Contains($".{property}", StringComparison.Ordinal));

        foreach (var setter in setters)
        {
            var defaults = game.Chain(setter).SelectMany(game.Leaves).ToArray();
            var tagged = defaults.Where(leaf => leaf.Text == tag).Select(leaf => leaf.Path).ToArray();
            var classes = defaults.Where(leaf => Text.ClassName(leaf.Text).Equals(effectName, StringComparison.OrdinalIgnoreCase)).Select(leaf => leaf.Path).ToArray();

            foreach (var (function, listing) in game.Functions(setter))
            {
                _functionsRead++;

                var statements = new Body(listing)
                    .Where(statement => statement.Contains('(') && !statement.TrimStart().StartsWith("if ", StringComparison.Ordinal) &&
                                        (statement.Contains($"'{tag}'", StringComparison.Ordinal) || Holds(statement, tagged)))
                    .Where(statement => Text.Word(effectName).IsMatch(statement.Expanded) || Holds(statement.Expanded, classes))
                    .DistinctBy(statement => statement.Expanded);

                foreach (var (at, expanded) in statements)
                {
                    Read(setter, $"assigns {tag}");
                    _close.Add(setter);
                    found.Add(expanded);
                    Console.WriteLine($"      {setter}  {function} at {at}:");
                    Console.WriteLine($"        {Text.Short(expanded, 900)}");
                    Defaults(setter, expanded);
                }
            }
        }

        if (found.Count == 0)
        {
            var unassigned = setters.Length > 0
                ? $"no function read assigns {tag} for this effect. Blueprints naming both: {string.Join(", ", setters)}"
                : $"no Blueprint has both the effect's name and {tag}";

            Console.WriteLine($"      {unassigned}");
            _unassigned = unassigned;
        }

        return found;
    }

    /// <summary>The array element a path is in, such as <c>Modifiers[0]</c>.</summary>
    private static string? Scope(string path) => Regex.Match(path, @"^(.*\])\.") is { Success: true } scope ? scope.Groups[1].Value : null;

    private List<Candidate> Candidates(
        string name, IReadOnlyList<Leaf> declaration, IReadOnlyList<string> wanted, string? calculation, IReadOnlyList<string> named,
        string code, string whole)
    {
        var found = new List<Candidate>();
        var words = Text.Words(name);
        var before = Regex.Matches(_before, @"\d+(?:\.\d+)?").Select(match => double.Parse(match.Value, CultureInfo.InvariantCulture)).Distinct().ToArray();

        foreach (var leaf in declaration.Where(leaf => leaf.Numbers.Any() && leaf.Path != "AbilityDynamicTextFloatIdentifier"))
        {
            found.Add(new Candidate("the token's declaration", leaf, leaf.Row is null ? 6 : 10, ["the token's own number"]));
        }

        foreach (var source in _sources)
        {
            var attributes = source.Leaves
                .Where(leaf => leaf.Path.EndsWith("Attribute", StringComparison.Ordinal) && Scope(leaf.Path) is not null)
                .GroupBy(leaf => Scope(leaf.Path)!)
                .ToDictionary(group => group.Key, group => group.First().Text, StringComparer.Ordinal);

            var isNamed = named.Contains(source.Asset, StringComparer.OrdinalIgnoreCase);
            var isClose = isNamed || source.Own || _close.Contains(source.Asset);
            var mentioned = isClose ? Mentioned(code, source.Leaves) : [];
            var around = isClose ? Mentioned(whole, source.Leaves) : [];

            var keyed = isClose ? Keyed(name, source) : [];

            foreach (var leaf in source.Leaves)
            {
                if (!leaf.Numbers.Any() && !leaf.IsMissingRow || leaf is { Number: 0, Row: null }) continue;
                if (leaf.Path.Contains("Tokens[", StringComparison.Ordinal) || Cosmetic.IsMatch(leaf.Path) && leaf.Row is null) continue;

                var score = 0;
                var reasons = new List<string> { source.Relation };

                void Add(int points, string reason)
                {
                    score += points;
                    reasons.Add(reason);
                }

                if (isClose && leaf.Path.Contains("Magnitude", StringComparison.Ordinal) && Scope(leaf.Path) is { } scope && attributes.TryGetValue(scope, out var on))
                {
                    if (wanted.Contains(on, StringComparer.OrdinalIgnoreCase)) Add(7, $"modifier of {on}, the attribute the token reads");
                    else Add(3, $"modifier of {on}");
                }

                if (isClose && calculation is not null && Shared(calculation, leaf.Path) > 0) Add(6, $"the token's Calculation is {calculation}");
                if (mentioned.Contains(leaf)) Add(6, "in the function above");
                else if (around.Contains(leaf)) Add(4, "in the function above, beside its result");
                if (keyed.Contains(Parent(leaf.Path))) Add(8, $"beside the text {name}");

                var place = $"{leaf.Path} {leaf.Row?.Split('.')[^1]}";
                var shared = words.Where(word => Text.Words(place).Any(other => Text.Alike(word, other))).ToArray();
                if (shared.Length > 0) Add(Math.Min(4, 2 * shared.Length), $"shares {string.Join(", ", shared)} with the token's name");

                if (isClose && before.Where(number => leaf.Numbers.Any(held => IsPrinted(held, number))).Cast<double?>().FirstOrDefault() is { } old)
                {
                    Add(old is <= 5 && old == Math.Floor(old) ? 1 : 3, $"{Text.Number(old)} in the previous build's description");
                }

                if (isNamed) Add(2, "in an asset the token names");
                else if (source.Own) Add(1, "in the entity's own data");

                found.Add(new Candidate(source.Asset, leaf, score, reasons));
            }
        }

        return
        [
            .. found.Where(candidate => candidate.Score > 0)
                .OrderByDescending(candidate => candidate.Score)
                .ThenBy(candidate => candidate.Leaf.Path, StringComparer.Ordinal)
                .DistinctBy(candidate => candidate.Leaf.Row ?? $"{candidate.Asset} {candidate.Leaf.Path}"),
        ];
    }

    private static bool IsPrinted(double held, double printed) =>
        Text.Near(held, printed) || Text.Near(held * 100, printed) || Text.Near(Math.Abs(held - 1) * 100, printed) && !Text.Near(held, 0);

    /// <summary>The name the game has for a level's or a hero's tag.</summary>
    private string Shipped(string tag) =>
        tag.Contains('.') && (_resolver?.Dungeons.For(tag) ?? _resolver?.Heroes.Shipped(tag)) is { } shipped ? $"  (\"{shipped}\")" : "";

    /// <summary>The format arguments whose key is the token.</summary>
    private static string[] Keyed(string name, Source source) =>
    [
        .. source.Leaves.Where(leaf => leaf.Text.Equals(name, StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(leaf.Path, @"(Key|ArgumentName)$"))
            .Select(leaf => Parent(leaf.Path))
            .Where(parent => parent.Length > 0),
    ];

    private static string Parent(string path) => path.LastIndexOf('.') is > 0 and var at ? path[..at] : "";

    /// <summary>Properties and curve rows a function has by name.</summary>
    private static HashSet<Leaf> Mentioned(string code, IReadOnlyList<Leaf> leaves)
    {
        var properties = leaves.ToLookup(leaf => Regex.Match(leaf.Path, @"^[^.\[]*").Value, StringComparer.Ordinal);
        var longest = properties.Select(property => property.Key).Where(property => property.Length > 0).OrderByDescending(property => property.Length).ToArray();
        var found = leaves.Where(leaf => leaf.Row is { } row && code.Contains(row, StringComparison.Ordinal)).ToHashSet();

        foreach (Match match in Regex.Matches(code, @"\b(?:self|default)\."))
        {
            var after = code.AsSpan(match.Index + match.Length);

            foreach (var property in longest)
            {
                if (!after.StartsWith(property, StringComparison.Ordinal)) continue;

                found.UnionWith(properties[property]);
                break;
            }
        }

        return found;
    }

    /// <summary>Prints the class defaults of the properties a function reads.</summary>
    private void Defaults(string package, string code)
    {
        foreach (var leaf in Mentioned(code, [.. game.Chain(package).SelectMany(game.Leaves)]).Where(leaf => leaf.Numbers.Any() || leaf.IsMissingRow))
        {
            Console.WriteLine($"        {leaf.Path} = {Text.Short(leaf.Text)}");
        }
    }

    private void Related()
    {
        Section($"Assets referring to the entity ({_referring.Count})");

        foreach (var package in _referring.OrderBy(package => !IsGameplay(package)).Take(_all ? int.MaxValue : MostReferring))
        {
            var places = game.Places(package, _names);
            Console.WriteLine($"  {package}  {(places.Count > 0 ? string.Join(", ", places.Take(4)) + (places.Count > 4 ? $" and {places.Count - 4} more" : "") : "imports it")}");
        }

        if (_referring.Count > MostReferring && !_all) Console.WriteLine($"  {_referring.Count - MostReferring} more under --all");

        Section("Assets the entity refers to");

        var own = _packages.SelectMany(package => game.Leaves(package).Select(leaf => (leaf.Path, leaf.Text)))
            .Concat(_rows.Where(row => row.Keyed).SelectMany(row => game.Flat(row.Row).Select(leaf => ($"{row.Asset} {leaf.Path}", leaf.Text))))
            .Where(pair => Text.IsAssetPath(pair.Item2) && !_packages.Contains(AbilityPresentationIndex.PackagePath(pair.Item2), StringComparer.OrdinalIgnoreCase))
            .GroupBy(pair => pair.Item2, StringComparer.OrdinalIgnoreCase)
            .Where(path => !path.Key.Contains(".Default__", StringComparison.Ordinal))
            .ToArray();

        foreach (var path in own) Console.WriteLine($"  {path.Key}  {path.First().Item1}");
        if (own.Length == 0) Console.WriteLine("  none");
    }

    private static void Section(string title)
    {
        Console.WriteLine();
        Console.WriteLine(title);
    }
}
