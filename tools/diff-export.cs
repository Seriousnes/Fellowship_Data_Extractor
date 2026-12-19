// Lists the documents and fields that differ between two exports.
//
//   dotnet run tools/diff-export.cs -- [<before>] [<after>] [--only <type>[:<id>] ...] [--full]
//       <before> is a git revision, an export folder or a file of documents. With none named it is HEAD, the committed
//       export. <after> is an export folder or a file of documents. With none named it is the highest
//       output/export-<build>, found from the current directory upwards.
//       --only keeps the documents of a type, or the one document of a type and id.
//       --full prints each value whole. A value is otherwise cut at 240 characters.
//
// A changed document prints one entry for each differing field, with its path, the value before and the value after.
// A list prints the elements only one side has. Documents of one type and id with the same changes print once.
// Exit codes: 0 compared, 2 bad arguments, no export, or a revision git cannot read.
#:property TargetFramework=net10.0
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

Console.OutputEncoding = Encoding.UTF8;

const string EntitiesFile = "entities.jsonl";
const string SettingsFile = "settings.json";
const string Revision = "HEAD";
const int MostCharacters = 240;

var full = false;
var only = new List<(string Type, long? Id)>();
var positional = new List<string>();

for (var at = 0; at < args.Length; at++)
{
    if (args[at] == "--full") full = true;
    else if (args[at] == "--only" && at + 1 < args.Length)
    {
        var parts = args[++at].Split(':');

        if (parts.Length > 2 || (parts.Length == 2 && !long.TryParse(parts[1], out _))) return Usage();

        only.Add((parts[0], parts.Length == 2 ? long.Parse(parts[1]) : null));
    }
    else if (args[at].StartsWith("--", StringComparison.Ordinal)) return Usage();
    else positional.Add(args[at]);
}

if (positional.Count > 2) return Usage();

IReadOnlyList<string> beforeLines, afterLines;
string beforeName, afterName;

try
{
    var after = positional.Count == 2 ? Named(positional[1]) : Highest();
    var before = positional.Count == 0 ? Revision : positional[0];

    afterName = after;
    afterLines = File.ReadAllLines(after);

    if (Directory.Exists(before) || File.Exists(before))
    {
        beforeName = Named(before);
        beforeLines = File.ReadAllLines(beforeName);
    }
    else
    {
        var tracked = Path.GetFileName(after) == EntitiesFile ? after : Highest();

        beforeName = $"{before}:{tracked}";
        beforeLines = Committed(before, tracked);
    }
}
catch (Exception unread) when (unread is IOException or InvalidOperationException)
{
    Console.Error.WriteLine(unread.Message);
    return 2;
}

var shared = Counts(beforeLines);
var changedAfter = new List<string>();

foreach (var line in afterLines)
{
    if (line.Length == 0) continue;
    if (shared.GetValueOrDefault(line) > 0) shared[line]--;
    else changedAfter.Add(line);
}

var changedBefore = shared.SelectMany(entry => Enumerable.Repeat(entry.Key, entry.Value)).ToList();

var older = Grouped(changedBefore, only);
var newer = Grouped(changedAfter, only);

int changed = 0, added = 0, removed = 0;
var byType = new SortedDictionary<string, int>(StringComparer.Ordinal);

Console.WriteLine($"before: {beforeName}");
Console.WriteLine($"after:  {afterName}");

foreach (var key in older.Keys.Union(newer.Keys).OrderBy(key => key.Type, StringComparer.Ordinal).ThenBy(key => key.Id))
{
    var was = older.GetValueOrDefault(key) ?? [];
    var now = newer.GetValueOrDefault(key) ?? [];
    var name = (now.FirstOrDefault() ?? was.FirstOrDefault())?["name"];
    var differing = 0;

    foreach (var entry in Paired(was, now, full ? int.MaxValue : MostCharacters).GroupBy(lines => string.Join('\n', lines)))
    {
        var count = entry.Count() > 1 ? $" ({entry.Count()} documents)" : "";

        Console.WriteLine($"== {key.Type} {key.Id} {name}{count}");
        Console.WriteLine(entry.Key);

        changed += entry.Count();
        differing += entry.Count();
    }

    var paired = Math.Min(was.Count, now.Count);

    for (var at = paired; at < now.Count; at++)
    {
        Console.WriteLine($"+ {key.Type} {key.Id} {name}");
        added++;
        differing++;
    }

    for (var at = paired; at < was.Count; at++)
    {
        Console.WriteLine($"- {key.Type} {key.Id} {name}");
        removed++;
        differing++;
    }

    byType[key.Type] = byType.GetValueOrDefault(key.Type) + differing;
}

Console.WriteLine(changed + added + removed == 0
    ? "No document differs."
    : $"{changed} documents changed, {added} added, {removed} removed: " +
      string.Join(", ", byType.Select(entry => $"{entry.Value} {entry.Key}")));

return 0;

static int Usage()
{
    Console.Error.WriteLine("usage: diff-export [<before>] [<after>] [--only <type>[:<id>] ...] [--full]");
    Console.Error.WriteLine("       <before>: a git revision (HEAD with none named), an export folder or a file of documents");
    Console.Error.WriteLine("       <after>: an export folder or a file of documents (the highest output/export-<build> with none named)");
    return 2;
}

static Dictionary<string, int> Counts(IEnumerable<string> lines)
{
    var counts = new Dictionary<string, int>(StringComparer.Ordinal);

    foreach (var line in lines)
    {
        if (line.Length > 0) counts[line] = counts.GetValueOrDefault(line) + 1;
    }

    return counts;
}

static Dictionary<(string Type, long Id), List<JsonObject>> Grouped(
    IEnumerable<string> lines, IReadOnlyList<(string Type, long? Id)> only)
{
    var grouped = new Dictionary<(string Type, long Id), List<JsonObject>>();

    foreach (var line in lines)
    {
        if (JsonNode.Parse(line) is not JsonObject document) continue;
        if (document["$type"]?.GetValue<string>() is not { } type) continue;
        if (document["id"] is not JsonValue value || !value.TryGetValue<long>(out var id)) continue;
        if (only.Count > 0 && !only.Any(kept => kept.Type == type && (kept.Id is null || kept.Id == id))) continue;

        if (!grouped.TryGetValue((type, id), out var held)) grouped[(type, id)] = held = [];

        held.Add(document);
    }

    return grouped;
}

static IEnumerable<IReadOnlyList<string>> Paired(List<JsonObject> was, List<JsonObject> now, int most)
{
    var pairs = was
        .SelectMany(before => now.Select(after => (Before: before, After: after, Apart: Apart(before, after))))
        .OrderBy(pair => pair.Apart)
        .ToList();

    var taken = new HashSet<JsonObject>();
    var chosen = new List<(JsonObject Before, JsonObject After)>();

    foreach (var pair in pairs)
    {
        if (taken.Contains(pair.Before) || taken.Contains(pair.After)) continue;

        taken.Add(pair.Before);
        taken.Add(pair.After);
        chosen.Add((pair.Before, pair.After));
    }

    foreach (var (before, after) in chosen)
    {
        var lines = new List<string>();

        Walk("", before, after, lines, most);

        yield return lines;
    }
}

static int Apart(JsonObject one, JsonObject other) =>
    one.Select(entry => entry.Key).Union(other.Select(entry => entry.Key))
        .Count(name => !JsonNode.DeepEquals(one[name], other[name]));

static void Walk(string path, JsonNode? was, JsonNode? now, List<string> lines, int most)
{
    if (JsonNode.DeepEquals(was, now)) return;

    if (was is JsonObject older && now is JsonObject newer)
    {
        foreach (var name in older.Select(entry => entry.Key).Union(newer.Select(entry => entry.Key)).ToArray())
        {
            Walk(path.Length == 0 ? name : $"{path}.{name}", older[name], newer[name], lines, most);
        }

        return;
    }

    if (was is JsonArray before && now is JsonArray after)
    {
        var removed = Unmatched(before, after);
        var added = Unmatched(after, before);

        if (removed.Count == 1 && added.Count == 1 && removed[0] is JsonObject && added[0] is JsonObject)
        {
            Walk($"{path}[{after.IndexOf(added[0])}]", removed[0], added[0], lines, most);
            return;
        }

        if (removed.Count == 0 && added.Count == 0) lines.Add($"   {path}\n     the same elements in another order");

        foreach (var element in removed) lines.Add($"   {path}[]\n     - {Short(element, most)}");
        foreach (var element in added) lines.Add($"   {path}[]\n     + {Short(element, most)}");

        return;
    }

    lines.Add($"   {path}\n     - {Short(was, most)}\n     + {Short(now, most)}");
}

static List<JsonNode?> Unmatched(JsonArray elements, JsonArray other)
{
    var counts = Counts(other.Select(Text));
    var unmatched = new List<JsonNode?>();

    foreach (var element in elements)
    {
        var text = Text(element);

        if (counts.GetValueOrDefault(text) > 0) counts[text]--;
        else unmatched.Add(element);
    }

    return unmatched;
}

static string Text(JsonNode? node) => node?.ToJsonString() ?? "null";

static string Short(JsonNode? node, int most)
{
    if (node is null) return "(absent)";

    var text = node.ToJsonString();

    return text.Length > most ? $"{text[..most]}... ({text.Length} characters, whole under --full)" : text;
}

static string Named(string path)
{
    var chosen = Directory.Exists(path) ? Path.Combine(path, EntitiesFile) : path;

    return File.Exists(chosen)
        ? Path.GetFullPath(chosen)
        : throw new FileNotFoundException($"{path} is neither an export folder nor a file of documents.");
}

static string Highest()
{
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

static IReadOnlyList<string> Committed(string revision, string file)
{
    var folder = Path.GetDirectoryName(file)!;
    var prefix = Git(folder, "rev-parse", "--show-prefix").Trim();

    return Git(folder, "show", $"{revision}:{prefix}{Path.GetFileName(file)}").Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
}

static string Git(string folder, params string[] arguments)
{
    var start = new ProcessStartInfo("git")
    {
        WorkingDirectory = folder,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        StandardOutputEncoding = Encoding.UTF8,
    };

    foreach (var argument in arguments) start.ArgumentList.Add(argument);

    using var git = Process.Start(start) ?? throw new InvalidOperationException("git did not start.");

    var errors = git.StandardError.ReadToEndAsync();
    var output = git.StandardOutput.ReadToEnd();

    git.WaitForExit();

    return git.ExitCode == 0
        ? output
        : throw new InvalidOperationException($"git {string.Join(' ', arguments)}: {errors.Result.Trim()}");
}
