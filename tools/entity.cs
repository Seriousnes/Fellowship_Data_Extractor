// Prints documents of the export.
//
//   dotnet run tools/entity.cs -- <type>:<id> [<type>:<id> ...] [--field <name> ...] [--export <folder|file>]
//       Each document of that $type and id as indented JSON, under a line with its type, id and name. An id has
//       several documents where the game has several variants of it, such as an item for each armor type.
//       --field prints the named top-level fields alone.
//   dotnet run tools/entity.cs -- find <name prefix> [--export <folder|file>]
//       $type, id and name of each document whose name starts with the prefix (case-insensitive).
//
// The export is the highest output/export-<build> with both entities.jsonl and settings.json, found from the current
// directory upwards. --export names an export folder or a file of documents, one for each line.
// Exit codes: 0 printed, 1 a named document is not in the export, 2 bad arguments or no export.
#:property TargetFramework=net10.0
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

Console.OutputEncoding = Encoding.UTF8;

const string EntitiesFile = "entities.jsonl";
const string SettingsFile = "settings.json";

string? named = null;
var fields = new List<string>();
var positional = new List<string>();

for (var at = 0; at < args.Length; at++)
{
    if (args[at] == "--export" && at + 1 < args.Length) named = args[++at];
    else if (args[at] == "--field" && at + 1 < args.Length) fields.Add(args[++at]);
    else if (args[at].StartsWith("--", StringComparison.Ordinal)) return Usage();
    else positional.Add(args[at]);
}

if (positional.Count == 0 || (positional[0] == "find" && positional.Count < 2)) return Usage();

string file;

try
{
    file = Export(named);
}
catch (Exception missing) when (missing is FileNotFoundException or DirectoryNotFoundException)
{
    Console.Error.WriteLine(missing.Message);
    return 2;
}

if (positional[0] == "find")
{
    var prefix = string.Join(' ', positional.Skip(1));
    var listed = new HashSet<string>(StringComparer.Ordinal);

    foreach (var document in Documents(file))
    {
        var name = document["name"]?.GetValue<string>() ?? "";

        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

        var line = $"{Type(document)}:{document["id"]} {name}";

        if (listed.Add(line)) Console.WriteLine(line);
    }

    return 0;
}

var wanted = new List<(string Type, long Id)>();

foreach (var key in positional)
{
    var parts = key.Split(':');

    if (parts.Length != 2 || !long.TryParse(parts[1], out var id))
    {
        Console.Error.WriteLine($"'{key}' is not a document. A document is <type>:<id>, such as effect:2205.");
        return 2;
    }

    wanted.Add((parts[0], id));
}

var indented = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
var found = wanted.ToDictionary(key => key, _ => new List<JsonObject>());
var types = new SortedSet<string>(StringComparer.Ordinal);

foreach (var document in Documents(file))
{
    if (Type(document) is not { } type) continue;

    types.Add(type);

    if (document["id"] is JsonValue value && value.TryGetValue<long>(out var id) && found.TryGetValue((type, id), out var held))
    {
        held.Add(document);
    }
}

var absent = 0;

foreach (var key in wanted)
{
    var held = found[key];

    if (held.Count == 0)
    {
        absent++;
        Console.Error.WriteLine(types.Contains(key.Type)
            ? $"{key.Type} {key.Id} is not in {file}."
            : $"'{key.Type}' is not a type in {file}. Types: {string.Join(", ", types)}.");
        continue;
    }

    for (var at = 0; at < held.Count; at++)
    {
        var document = held[at];
        var count = held.Count > 1 ? $" ({at + 1} of {held.Count})" : "";

        Console.WriteLine($"== {key.Type} {key.Id} {document["name"]}{count}");
        Console.WriteLine(fields.Count == 0
            ? document.ToJsonString(indented)
            : new JsonObject(document
                .Where(entry => fields.Contains(entry.Key))
                .Select(entry => KeyValuePair.Create(entry.Key, entry.Value?.DeepClone()))).ToJsonString(indented));
    }
}

return absent > 0 ? 1 : 0;

static int Usage()
{
    Console.Error.WriteLine("usage: entity <type>:<id> [<type>:<id> ...] [--field <name> ...] [--export <folder|file>]");
    Console.Error.WriteLine("       entity find <name prefix> [--export <folder|file>]");
    return 2;
}

static string? Type(JsonObject document) => document["$type"]?.GetValue<string>();

static IEnumerable<JsonObject> Documents(string file)
{
    foreach (var line in File.ReadLines(file))
    {
        if (line.Length > 0 && JsonNode.Parse(line) is JsonObject document) yield return document;
    }
}

static string Export(string? named)
{
    if (named is not null)
    {
        var chosen = Directory.Exists(named) ? Path.Combine(named, EntitiesFile) : named;

        return File.Exists(chosen)
            ? Path.GetFullPath(chosen)
            : throw new FileNotFoundException($"{named} is neither an export folder nor a file of documents.");
    }

    for (var folder = new DirectoryInfo(Environment.CurrentDirectory); folder is not null; folder = folder.Parent)
    {
        var output = new DirectoryInfo(Path.Combine(folder.FullName, "output"));

        if (!output.Exists) continue;

        var highest = output.GetDirectories("export-*")
            .Where(build => File.Exists(Path.Combine(build.FullName, EntitiesFile)) &&
                            File.Exists(Path.Combine(build.FullName, SettingsFile)))
            .OrderByDescending(build => long.TryParse(build.Name["export-".Length..], out var number) ? number : -1)
            .FirstOrDefault();

        if (highest is not null) return Path.Combine(highest.FullName, EntitiesFile);
    }

    throw new DirectoryNotFoundException($"No output/export-<build> with {EntitiesFile} and {SettingsFile} above this folder.");
}
