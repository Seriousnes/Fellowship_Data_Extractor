#:property TargetFramework=net10.0
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

const int ExampleCap = 6;
const int GroupLinesPerType = 3;
const int FieldNameCap = 6;

string? jsonOut = null;
string? outputRoot = null;
var positional = new List<string>();
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--json" when i + 1 < args.Length:
            jsonOut = args[++i];
            break;
        case "--output" when i + 1 < args.Length:
            outputRoot = args[++i];
            break;
        case "-h" or "--help":
            Console.WriteLine("dotnet run tools/compare-builds.cs -- [older] [newer] [--json <file>] [--output <output folder>]");
            Console.WriteLine("Each build is a build id or an export folder. With none named, the two highest builds in output/ are compared.");
            Console.WriteLine("Exit 0: nothing lost. Exit 1: a type, a field on any entity or a settings.json member was lost. Exit 2: the comparison could not run.");
            return 0;
        default:
            positional.Add(args[i]);
            break;
    }
}

try
{
    if (positional.Count is not (0 or 2))
        return Fail("Name no builds or both builds: [older] [newer].");

    outputRoot ??= FindOutputRoot();
    string olderDir, newerDir;
    if (positional.Count == 2)
    {
        olderDir = ResolveExport(positional[0], outputRoot);
        newerDir = ResolveExport(positional[1], outputRoot);
    }
    else
    {
        if (outputRoot is null)
            return Fail("No output/ folder found from the current directory upward. Pass --output <folder>.");
        var builds = ListBuilds(outputRoot);
        if (builds.Count < 2)
            return Fail($"{outputRoot} has {builds.Count} export folders with entities.jsonl and settings.json; two are needed.");
        olderDir = builds[^2].Dir;
        newerDir = builds[^1].Dir;
    }

    var older = Build.Load(olderDir);
    var newer = Build.Load(newerDir);
    var result = Comparison.Compare(older, newer);
    Console.Write(Report.Render(result, ExampleCap, GroupLinesPerType, FieldNameCap));

    if (jsonOut is not null)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        File.WriteAllText(jsonOut, JsonSerializer.Serialize(result, options));
        Console.WriteLine($"Full result written to {jsonOut}");
    }

    return result.Lost ? 1 : 0;
}
catch (Exception ex) when (ex is IOException or JsonException or ArgumentException or InvalidOperationException)
{
    return Fail(ex.Message);
}

static int Fail(string message)
{
    Console.Error.WriteLine($"compare-builds: {message}");
    return 2;
}

static string? FindOutputRoot()
{
    for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
    {
        var candidate = Path.Combine(dir.FullName, "output");
        if (Directory.Exists(candidate) && Directory.EnumerateDirectories(candidate, "export-*").Any())
            return candidate;
    }
    return null;
}

static List<(long Id, string Dir)> ListBuilds(string outputRoot) =>
    Directory.EnumerateDirectories(outputRoot, "export-*")
        .Select(d => (Ok: long.TryParse(Path.GetFileName(d)["export-".Length..], out var id), Id: id, Dir: d))
        .Where(b => b.Ok
            && File.Exists(Path.Combine(b.Dir, "entities.jsonl"))
            && File.Exists(Path.Combine(b.Dir, "settings.json")))
        .Select(b => (b.Id, b.Dir))
        .OrderBy(b => b.Id)
        .ToList();

static string ResolveExport(string argument, string? outputRoot)
{
    if (Directory.Exists(argument))
        return Path.GetFullPath(argument);
    if (outputRoot is not null)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputRoot));
        var byId = Path.GetFullPath(Path.Combine(root, "export-" + argument));
        var relative = Path.GetRelativePath(root, byId);
        if (relative is not ("." or "..")
            && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && !Path.IsPathRooted(relative)
            && Directory.Exists(byId))
            return byId;
    }
    throw new IOException($"No export folder for '{argument}'.");
}

sealed class Entity
{
    public string Type = "";
    public string Id = "";
    public string RawId = "";
    public string? Name;
    public string Hash = "";
    public int[] RawPaths = [];
    public int[] Paths = [];
    public Dictionary<string, HashSet<string>> MapKeys = new(StringComparer.Ordinal);
}

sealed class Build
{
    public string Label = "";
    public Dictionary<(string Type, string Id), Entity> Entities = new();
    public int SharedIds;
    public JsonElement Settings;

    public static Build Load(string dir)
    {
        var entitiesFile = Path.Combine(dir, "entities.jsonl");
        var settingsFile = Path.Combine(dir, "settings.json");
        if (!File.Exists(entitiesFile)) throw new IOException($"Missing {entitiesFile}.");
        if (!File.Exists(settingsFile)) throw new IOException($"Missing {settingsFile}.");

        var name = Path.GetFileName(dir.TrimEnd('/', '\\'));
        var build = new Build
        {
            Label = name.StartsWith("export-", StringComparison.Ordinal) ? name["export-".Length..] : name,
        };

        var all = new List<Entity>();
        var line = 0;
        foreach (var raw in File.ReadLines(entitiesFile))
        {
            line++;
            if (string.IsNullOrWhiteSpace(raw)) continue;
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new JsonException($"{entitiesFile} line {line} is not an object.");

            var type = root.TryGetProperty("$type", out var t) && t.ValueKind == JsonValueKind.String
                ? t.GetString()!
                : "(no $type)";
            var id = root.TryGetProperty("id", out var i) && i.ValueKind != JsonValueKind.Null
                ? i.ToString()
                : "#line" + line;
            var entity = new Entity
            {
                Type = type,
                Id = id,
                RawId = id,
                Name = root.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null,
                Hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))),
            };
            var paths = new HashSet<int>();
            Flatten.Collect(root, "", paths, true);
            entity.RawPaths = [.. paths];
            all.Add(entity);
        }

        foreach (var group in all.GroupBy(e => (e.Type, e.Id)))
        {
            var members = group.ToList();
            if (members.Count == 1)
            {
                build.Entities[group.Key] = members[0];
                continue;
            }
            build.SharedIds += members.Count;
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var e in members)
            {
                var key = e.Id + "/" + (e.Name ?? "");
                var n = seen.GetValueOrDefault(key);
                seen[key] = n + 1;
                e.Id = n == 0 ? key : key + "#" + (n + 1);
                build.Entities[(e.Type, e.Id)] = e;
            }
        }

        build.Settings = JsonDocument.Parse(File.ReadAllText(settingsFile)).RootElement;
        return build;
    }
}

static class Flatten
{
    public const char Separator = '\u001f';
    static readonly Dictionary<string, int> Ids = new(StringComparer.Ordinal);
    static readonly List<string> Names = [];

    public static string Name(int id) => Names[id];

    public static int Intern(string path)
    {
        if (!Ids.TryGetValue(path, out var id))
        {
            id = Names.Count;
            Ids[path] = id;
            Names.Add(path);
        }
        return id;
    }

    public static bool Collect(JsonElement element, string path, HashSet<int> set, bool root)
    {
        bool present;
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                present = false;
                foreach (var property in element.EnumerateObject())
                {
                    var child = path.Length == 0 ? property.Name : path + Separator + property.Name;
                    if (Collect(property.Value, child, set, false)) present = true;
                }
                break;
            case JsonValueKind.Array:
                present = false;
                var childPath = path + "[]";
                foreach (var item in element.EnumerateArray())
                    if (Collect(item, childPath, set, false)) present = true;
                break;
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                present = false;
                break;
            case JsonValueKind.String:
                present = element.GetString()!.Length > 0;
                break;
            default:
                present = true;
                break;
        }
        if (present && !root) set.Add(Intern(path));
        return present;
    }
}

sealed class FieldLoss
{
    public string Path { get; set; } = "";
    public int EntitiesLost { get; set; }
    public int OlderCount { get; set; }
    public int NewerCount { get; set; }
    public bool WholeType { get; set; }
    public bool Nested { get; set; }
    public List<string> Examples { get; set; } = [];
}

sealed class FieldGain
{
    public string Path { get; set; } = "";
    public int EntitiesGained { get; set; }
    public int OlderCount { get; set; }
    public int NewerCount { get; set; }
    public bool WholeType { get; set; }
    public bool Nested { get; set; }
    public List<string> Examples { get; set; } = [];
}

sealed class MapKeyDelta
{
    public string Path { get; set; } = "";
    public int Entities { get; set; }
    public int DistinctKeys { get; set; }
    public List<string> TopKeys { get; set; } = [];
}

sealed class LossGroup
{
    public List<string> Fields { get; set; } = [];
    public bool Reduced { get; set; }
    public List<string> Kept { get; set; } = [];
    [JsonIgnore] public Dictionary<string, int> FieldCounts { get; set; } = new(StringComparer.Ordinal);
    public int Count { get; set; }
    public List<string> Examples { get; set; } = [];
}

sealed class TypeSummary
{
    public string Type { get; set; } = "";
    public int Older { get; set; }
    public int Newer { get; set; }
    public int Added { get; set; }
    public int Removed { get; set; }
    public int Changed { get; set; }
    public List<string> AddedExamples { get; set; } = [];
    public List<string> RemovedExamples { get; set; } = [];
    public List<string> AddedIds { get; set; } = [];
    public List<string> RemovedIds { get; set; } = [];
    public List<string> MapPaths { get; set; } = [];
    public int EntitiesLosingFields { get; set; }
    public List<LossGroup> LossGroups { get; set; } = [];
    public List<FieldLoss> FieldsLost { get; set; } = [];
    public List<FieldGain> FieldsGained { get; set; } = [];
    public List<MapKeyDelta> MapKeysLost { get; set; } = [];
    public List<MapKeyDelta> MapKeysGained { get; set; } = [];
}

sealed class SettingsSection
{
    public string Section { get; set; } = "";
    public int Added { get; set; }
    public int Removed { get; set; }
    public int Changed { get; set; }
    public List<string> AddedPaths { get; set; } = [];
    public List<string> RemovedPaths { get; set; } = [];
    public List<string> ChangedPaths { get; set; } = [];
}

sealed class Result
{
    public string Older { get; set; } = "";
    public string Newer { get; set; } = "";
    public bool Lost { get; set; }
    public int OlderSharedIds { get; set; }
    public int NewerSharedIds { get; set; }
    public List<string> TypesGained { get; set; } = [];
    public List<string> TypesLost { get; set; } = [];
    public List<TypeSummary> Types { get; set; } = [];
    public List<SettingsSection> Settings { get; set; } = [];
}

static class Comparison
{
    const int MapMinimumKeys = 10;
    const int MapFrequencyDivisor = 10;
    const int ReducedMinimumOlderFields = 4;

    public static Result Compare(Build older, Build newer)
    {
        var result = new Result { Older = older.Label, Newer = newer.Label, OlderSharedIds = older.SharedIds, NewerSharedIds = newer.SharedIds };

        var oldTypes = older.Entities.Values.Select(e => e.Type).ToHashSet(StringComparer.Ordinal);
        var newTypes = newer.Entities.Values.Select(e => e.Type).ToHashSet(StringComparer.Ordinal);
        result.TypesGained = [.. newTypes.Except(oldTypes).Order(StringComparer.Ordinal)];
        result.TypesLost = [.. oldTypes.Except(newTypes).Order(StringComparer.Ordinal)];

        var oldByType = older.Entities.Values.GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.ToList());
        var newByType = newer.Entities.Values.GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var type in oldTypes.Union(newTypes).Order(StringComparer.Ordinal))
        {
            oldByType.TryGetValue(type, out var oldList);
            newByType.TryGetValue(type, out var newList);
            oldList ??= [];
            newList ??= [];
            var summary = new TypeSummary { Type = type, Older = oldList.Count, Newer = newList.Count };

            summary.MapPaths = Collapse.Apply(oldList.Concat(newList).ToList());

            var oldIds = oldList.ToDictionary(e => e.Id, StringComparer.Ordinal);
            var newIds = newList.ToDictionary(e => e.Id, StringComparer.Ordinal);
            var addedIds = newIds.Keys.Where(k => !oldIds.ContainsKey(k)).Order(IdOrder.Instance).ToList();
            var removedIds = oldIds.Keys.Where(k => !newIds.ContainsKey(k)).Order(IdOrder.Instance).ToList();
            summary.Added = addedIds.Count;
            summary.Removed = removedIds.Count;
            summary.AddedIds = addedIds;
            summary.RemovedIds = removedIds;
            summary.AddedExamples = [.. addedIds.Select(id => Label(newIds[id]))];
            summary.RemovedExamples = [.. removedIds.Select(id => Label(oldIds[id]))];

            var oldCounts = new Dictionary<int, int>();
            var newCounts = new Dictionary<int, int>();
            foreach (var e in oldList) foreach (var p in e.Paths) oldCounts[p] = oldCounts.GetValueOrDefault(p) + 1;
            foreach (var e in newList) foreach (var p in e.Paths) newCounts[p] = newCounts.GetValueOrDefault(p) + 1;

            var lostBy = new Dictionary<int, List<string>>();
            var gainedBy = new Dictionary<int, List<string>>();
            var keyLost = new Dictionary<string, (int Entities, Dictionary<string, int> Keys)>(StringComparer.Ordinal);
            var keyGained = new Dictionary<string, (int Entities, Dictionary<string, int> Keys)>(StringComparer.Ordinal);
            var groups = new Dictionary<string, LossGroup>(StringComparer.Ordinal);

            foreach (var id in oldIds.Keys.Order(IdOrder.Instance))
            {
                var before = oldIds[id];
                if (!newIds.TryGetValue(id, out var after)) continue;
                if (before.Hash != after.Hash) summary.Changed++;

                var beforeSet = before.Paths.ToHashSet();
                var afterSet = after.Paths.ToHashSet();
                var label = Label(after);
                var lostNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (var p in beforeSet)
                    if (!afterSet.Contains(p)) { Add(lostBy, p, label); lostNames.Add(Flatten.Name(p)); }
                foreach (var p in afterSet)
                    if (!beforeSet.Contains(p)) Add(gainedBy, p, label);

                var keyTokens = new List<string>();
                foreach (var (map, keys) in before.MapKeys)
                {
                    after.MapKeys.TryGetValue(map, out var afterKeys);
                    var gone = keys.Where(k => afterKeys is null || !afterKeys.Contains(k)).ToList();
                    if (gone.Count == 0) continue;
                    Record(keyLost, map, gone);
                    if (!lostNames.Contains(map)) keyTokens.Add(map + " (some keys)");
                }
                foreach (var (map, keys) in after.MapKeys)
                {
                    before.MapKeys.TryGetValue(map, out var beforeKeys);
                    var added = keys.Where(k => beforeKeys is null || !beforeKeys.Contains(k)).ToList();
                    if (added.Count > 0) Record(keyGained, map, added);
                }

                var fields = lostNames
                    .Where(n => Parent(n) is not { } parent || !lostNames.Contains(parent))
                    .Concat(keyTokens)
                    .Order(StringComparer.Ordinal)
                    .ToList();
                if (fields.Count == 0) continue;

                var beforeTop = TopLevel(before);
                var afterTop = TopLevel(after);
                var reduced = afterTop.Count <= 1 && beforeTop.Count >= ReducedMinimumOlderFields;
                var kept = reduced ? afterTop.Order(StringComparer.Ordinal).ToList() : [];
                var key = reduced ? "R:" + string.Join(",", kept) : string.Join("|", fields);
                if (!groups.TryGetValue(key, out var group))
                    groups[key] = group = new LossGroup { Fields = fields, Reduced = reduced, Kept = kept };
                group.Count++;
                foreach (var fieldName in fields) group.FieldCounts[fieldName] = group.FieldCounts.GetValueOrDefault(fieldName) + 1;
                group.Examples.Add(label);
            }

            foreach (var g in groups.Values.Where(g => g.Reduced))
                g.Fields = [.. g.FieldCounts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key)];
            summary.EntitiesLosingFields = groups.Values.Sum(g => g.Count);
            summary.LossGroups = [.. groups.Values
                .OrderByDescending(g => g.Reduced)
                .ThenByDescending(g => g.Count)
                .ThenBy(g => string.Join("|", g.Fields), StringComparer.Ordinal)];

            summary.FieldsLost = [.. lostBy
                .Select(kv => new FieldLoss
                {
                    Path = Flatten.Name(kv.Key),
                    EntitiesLost = kv.Value.Count,
                    OlderCount = oldCounts.GetValueOrDefault(kv.Key),
                    NewerCount = newCounts.GetValueOrDefault(kv.Key),
                    WholeType = newCounts.GetValueOrDefault(kv.Key) == 0,
                    Examples = kv.Value,
                })
                .OrderByDescending(f => f.WholeType)
                .ThenByDescending(f => f.EntitiesLost)
                .ThenBy(f => f.Path, StringComparer.Ordinal)];

            summary.FieldsGained = [.. gainedBy
                .Select(kv => new FieldGain
                {
                    Path = Flatten.Name(kv.Key),
                    EntitiesGained = kv.Value.Count,
                    OlderCount = oldCounts.GetValueOrDefault(kv.Key),
                    NewerCount = newCounts.GetValueOrDefault(kv.Key),
                    WholeType = oldCounts.GetValueOrDefault(kv.Key) == 0,
                    Examples = kv.Value,
                })
                .OrderByDescending(f => f.WholeType)
                .ThenByDescending(f => f.EntitiesGained)
                .ThenBy(f => f.Path, StringComparer.Ordinal)];

            Fold(summary.FieldsLost.Select(f => (f.Path, f.EntitiesLost, f.WholeType, f.Examples, (Action)(() => f.Nested = true))));
            Fold(summary.FieldsGained.Select(f => (f.Path, f.EntitiesGained, f.WholeType, f.Examples, (Action)(() => f.Nested = true))));
            summary.MapKeysLost = ToDeltas(keyLost);
            summary.MapKeysGained = ToDeltas(keyGained);
            result.Types.Add(summary);
        }

        result.Settings = CompareSettings(older.Settings, newer.Settings);
        result.Lost = result.TypesLost.Count > 0
            || result.Types.Any(t => t.EntitiesLosingFields > 0)
            || result.Settings.Any(s => s.Removed > 0);
        return result;
    }

    static void Record(Dictionary<string, (int Entities, Dictionary<string, int> Keys)> into, string map, List<string> keys)
    {
        if (!into.TryGetValue(map, out var entry)) into[map] = entry = (0, new Dictionary<string, int>(StringComparer.Ordinal));
        foreach (var k in keys) entry.Keys[k] = entry.Keys.GetValueOrDefault(k) + 1;
        into[map] = (entry.Entities + 1, entry.Keys);
    }

    static List<MapKeyDelta> ToDeltas(Dictionary<string, (int Entities, Dictionary<string, int> Keys)> source) =>
        [.. source
            .Select(kv => new MapKeyDelta
            {
                Path = kv.Key,
                Entities = kv.Value.Entities,
                DistinctKeys = kv.Value.Keys.Count,
                TopKeys = [.. kv.Value.Keys.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal).Take(5).Select(k => k.Key)],
            })
            .OrderByDescending(d => d.Entities)
            .ThenBy(d => d.Path, StringComparer.Ordinal)];

    static HashSet<string> TopLevel(Entity e)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in e.Paths)
        {
            var name = Flatten.Name(p);
            var end = name.IndexOfAny(['.', '[']);
            var top = end < 0 ? name : name[..end];
            if (top is not ("$type" or "id")) set.Add(top);
        }
        return set;
    }

    static string? Parent(string path)
    {
        if (path.EndsWith("[]", StringComparison.Ordinal)) return path[..^2];
        var dot = path.LastIndexOf('.');
        return dot < 0 ? null : path[..dot];
    }

    static void Fold(IEnumerable<(string Path, int Count, bool Whole, List<string> Examples, Action MarkNested)> items)
    {
        var list = items.ToList();
        var byPath = list.ToDictionary(i => i.Path, StringComparer.Ordinal);
        foreach (var item in list)
        {
            var parent = Parent(item.Path);
            if (parent is not null
                && byPath.TryGetValue(parent, out var p)
                && p.Count == item.Count
                && p.Whole == item.Whole
                && p.Examples.SequenceEqual(item.Examples))
                item.MarkNested();
        }
    }

    static void Add(Dictionary<int, List<string>> map, int key, string label)
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = [];
        list.Add(label);
    }

    public static string Label(Entity e) => e.Name is { Length: > 0 } ? $"{e.RawId} {e.Name}" : e.RawId;

    public static bool IsMap(int keyCount, long occurrences, int owners) =>
        keyCount >= MapMinimumKeys && occurrences * MapFrequencyDivisor <= (long)owners * keyCount;

    static List<SettingsSection> CompareSettings(JsonElement older, JsonElement newer)
    {
        var a = new Dictionary<string, string>(StringComparer.Ordinal);
        var b = new Dictionary<string, string>(StringComparer.Ordinal);
        Leaves(older, "", a);
        Leaves(newer, "", b);
        var sections = new Dictionary<string, SettingsSection>(StringComparer.Ordinal);
        SettingsSection Section(string path)
        {
            var end = path.IndexOfAny(['.', '[']);
            var key = end < 0 ? path : path[..end];
            if (!sections.TryGetValue(key, out var s)) sections[key] = s = new SettingsSection { Section = key };
            return s;
        }
        foreach (var (path, value) in a)
        {
            if (path == "buildDate") continue;
            if (!b.TryGetValue(path, out var other)) { var s = Section(path); s.Removed++; s.RemovedPaths.Add(path); }
            else if (other != value) { var s = Section(path); s.Changed++; s.ChangedPaths.Add(path); }
        }
        foreach (var path in b.Keys)
        {
            if (path == "buildDate") continue;
            if (!a.ContainsKey(path)) { var s = Section(path); s.Added++; s.AddedPaths.Add(path); }
        }
        foreach (var s in sections.Values)
        {
            s.AddedPaths.Sort(StringComparer.Ordinal);
            s.RemovedPaths.Sort(StringComparer.Ordinal);
            s.ChangedPaths.Sort(StringComparer.Ordinal);
        }
        return [.. sections.Values.OrderBy(s => s.Section, StringComparer.Ordinal)];
    }

    static void Leaves(JsonElement element, string path, Dictionary<string, string> into)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in element.EnumerateObject())
                    Leaves(p.Value, path.Length == 0 ? p.Name : path + "." + p.Name, into);
                break;
            case JsonValueKind.Array:
                var used = new HashSet<string>(StringComparer.Ordinal);
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    var key = ElementKey(item) ?? index.ToString();
                    if (!used.Add(key)) { key = index.ToString(); used.Add(key); }
                    Leaves(item, $"{path}[{key}]", into);
                    index++;
                }
                break;
            default:
                into[path] = element.GetRawText();
                break;
        }
    }

    static string? ElementKey(JsonElement item)
    {
        if (item.ValueKind == JsonValueKind.String) return item.GetString();
        if (item.ValueKind != JsonValueKind.Object) return null;
        foreach (var name in (string[])["name", "id", "key"])
            if (item.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                return v.ToString();
        return null;
    }
}

static class Collapse
{
    public static List<string> Apply(List<Entity> entities)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var e in entities)
            foreach (var p in e.RawPaths)
            {
                var name = Flatten.Name(p);
                counts[name] = counts.GetValueOrDefault(name) + 1;
            }

        var children = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var path in counts.Keys)
        {
            var parts = path.Split(Flatten.Separator);
            var prefix = parts[0];
            for (var j = 1; j < parts.Length; j++)
            {
                var child = prefix + Flatten.Separator + parts[j];
                if (!children.TryGetValue(prefix, out var set)) children[prefix] = set = new HashSet<string>(StringComparer.Ordinal);
                set.Add(child);
                prefix = child;
            }
        }

        var maps = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (parent, set) in children)
        {
            long occurrences = 0;
            foreach (var child in set) occurrences += counts.GetValueOrDefault(child);
            if (Comparison.IsMap(set.Count, occurrences, counts.GetValueOrDefault(parent)))
                maps.Add(parent);
        }

        var cache = new Dictionary<int, (int Collapsed, string? Map, string? Key)>();
        foreach (var e in entities)
        {
            var paths = new HashSet<int>();
            e.MapKeys = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var raw in e.RawPaths)
            {
                if (!cache.TryGetValue(raw, out var entry))
                    cache[raw] = entry = Rewrite(Flatten.Name(raw), maps);
                paths.Add(entry.Collapsed);
                if (entry.Map is not null)
                {
                    if (!e.MapKeys.TryGetValue(entry.Map, out var keys))
                        e.MapKeys[entry.Map] = keys = new HashSet<string>(StringComparer.Ordinal);
                    keys.Add(entry.Key!);
                }
            }
            e.Paths = [.. paths];
        }

        return [.. maps.Where(m => !HasMapAncestor(m, maps))
            .Select(m => m.Replace(Flatten.Separator, '.') + ".*")
            .Order(StringComparer.Ordinal)];
    }

    static bool HasMapAncestor(string map, HashSet<string> maps)
    {
        var index = map.LastIndexOf(Flatten.Separator);
        while (index > 0)
        {
            if (maps.Contains(map[..index])) return true;
            index = map.LastIndexOf(Flatten.Separator, index - 1);
        }
        return false;
    }

    static (int Collapsed, string? Map, string? Key) Rewrite(string raw, HashSet<string> maps)
    {
        var parts = raw.Split(Flatten.Separator);
        var shown = new List<string>(parts.Length);
        var prefix = "";
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0 && maps.Contains(prefix))
            {
                var map = string.Join('.', shown) + ".*";
                shown.Add("*");
                var name = string.Join('.', shown.Concat(parts.Skip(i + 1).Select(Segment)));
                return (Flatten.Intern(name), i == parts.Length - 1 ? map : null, i == parts.Length - 1 ? parts[i] : null);
            }
            shown.Add(Segment(parts[i]));
            prefix = i == 0 ? parts[0] : prefix + Flatten.Separator + parts[i];
        }
        return (Flatten.Intern(string.Join('.', shown)), null, null);
    }

    static string Segment(string key)
    {
        foreach (var c in key)
            if (c is < '0' or > '9') return key;
        return "*";
    }
}

sealed class IdOrder : IComparer<string>
{
    public static readonly IdOrder Instance = new();

    public int Compare(string? x, string? y)
    {
        if (long.TryParse(x, out var a) && long.TryParse(y, out var b)) return a.CompareTo(b);
        return string.CompareOrdinal(x, y);
    }
}

static class Report
{
    public static string Render(Result r, int examples, int groupLines, int fieldNames)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Compare builds {r.Older} -> {r.Newer}: {(r.Lost ? "LOST" : "nothing lost")}");
        if (r.OlderSharedIds + r.NewerSharedIds > 0)
            sb.AppendLine($"Entities sharing an id within a type are keyed id/name: {r.OlderSharedIds} in {r.Older}, {r.NewerSharedIds} in {r.Newer}.");

        sb.AppendLine();
        sb.AppendLine("== Losses ==");
        var lossTypes = r.Types.Where(t => t.EntitiesLosingFields > 0).ToList();
        var settingsLost = r.Settings.Where(s => s.Removed > 0).ToList();
        if (r.TypesLost.Count == 0 && lossTypes.Count == 0 && settingsLost.Count == 0)
            sb.AppendLine("none");
        foreach (var type in r.TypesLost)
        {
            var t = r.Types.First(x => x.Type == type);
            sb.AppendLine($"TYPE LOST: {type} ({t.Older} entities in {r.Older}, 0 in {r.Newer})");
        }
        foreach (var t in lossTypes)
        {
            var gone = t.FieldsLost.Where(f => f.WholeType && !f.Nested).ToList();
            sb.AppendLine($"{t.Type}: {t.EntitiesLosingFields} of {t.Older} entities lost fields in {t.LossGroups.Count} patterns");
            foreach (var g in t.LossGroups.Take(groupLines))
            {
                var names = string.Join(", ", g.Fields.Take(fieldNames)) + (g.Fields.Count > fieldNames ? $", +{g.Fields.Count - fieldNames} more" : "");
                var reduced = g.Reduced ? $"REDUCED to {{{string.Join(", ", g.Kept)}}}, " : "";
                sb.AppendLine($"  {g.Count} {reduced}lost {names}: {string.Join("; ", g.Examples.Take(examples))}{(g.Count > examples ? "; ..." : "")}");
            }
            if (t.LossGroups.Count > groupLines)
                sb.AppendLine($"  +{t.LossGroups.Count - groupLines} more patterns, {t.LossGroups.Skip(groupLines).Sum(g => g.Count)} entities (see --json)");
            if (gone.Count > 0)
                sb.AppendLine($"  GONE from every entity: {string.Join(", ", gone.Take(fieldNames).Select(f => f.Path))}{(gone.Count > fieldNames ? $", +{gone.Count - fieldNames} more" : "")}");
            foreach (var m in t.MapKeysLost.Take(2))
                sb.AppendLine($"  {m.Path}: {m.Entities} entities lost {m.DistinctKeys} keys, e.g. {string.Join(", ", m.TopKeys.Take(3))}");
        }
        foreach (var s in settingsLost)
            sb.AppendLine($"settings.json {s.Section}: {s.Removed} members removed, e.g. {string.Join(", ", s.RemovedPaths.Take(2))}");

        sb.AppendLine();
        sb.AppendLine("== Entity types ==");
        foreach (var type in r.TypesGained) sb.AppendLine($"TYPE GAINED: {type}");
        sb.AppendLine($"{"type",-20}{r.Older,10}{r.Newer,10}{"added",7}{"removed",8}{"changed",8}");
        var moved = r.Types.Where(t => t.Added + t.Removed + t.Changed + (t.Older - t.Newer) != 0 || t.Older != t.Newer).ToList();
        foreach (var t in moved)
            sb.AppendLine($"{t.Type,-20}{t.Older,10}{t.Newer,10}{t.Added,7}{t.Removed,8}{t.Changed,8}");
        var still = r.Types.Except(moved).ToList();
        if (still.Count > 0)
            sb.AppendLine($"unchanged: {string.Join(", ", still.Select(t => $"{t.Type} {t.Newer}"))}");

        sb.AppendLine();
        sb.AppendLine("== Entities added and removed ==");
        var any = false;
        foreach (var t in r.Types.Where(t => t.Added > 0 || t.Removed > 0))
        {
            any = true;
            if (t.Added > 0)
                sb.AppendLine($"{t.Type} +{t.Added}: {string.Join("; ", t.AddedExamples.Take(examples))}{(t.Added > examples ? "; ..." : "")}");
            if (t.Removed > 0)
                sb.AppendLine($"{t.Type} -{t.Removed}: {string.Join("; ", t.RemovedExamples.Take(examples))}{(t.Removed > examples ? "; ..." : "")}");
        }
        if (!any) sb.AppendLine("none");

        sb.AppendLine();
        sb.AppendLine("== Fields gained ==");
        any = false;
        foreach (var t in r.Types)
        {
            var shown = t.FieldsGained.Where(f => !f.Nested).ToList();
            if (shown.Count == 0 && t.MapKeysGained.Count == 0) continue;
            any = true;
            var top = shown.Take(3).Select(f => $"{(f.WholeType ? "NEW " : "")}{f.Path} x{f.EntitiesGained}");
            var maps = t.MapKeysGained.Take(2).Select(m => $"{m.Path} {m.DistinctKeys} keys on {m.Entities}");
            sb.AppendLine($"{t.Type}: {shown.Count} paths gained ({shown.Count(f => f.WholeType)} new to the type): {string.Join("; ", top.Concat(maps))}");
        }
        if (!any) sb.AppendLine("none");

        sb.AppendLine();
        sb.AppendLine("== settings.json (buildDate excluded) ==");
        if (r.Settings.Count == 0) sb.AppendLine("no differences");
        foreach (var s in r.Settings)
        {
            var sample = s.RemovedPaths.Take(1).Select(p => "- " + p).Concat(s.AddedPaths.Take(1).Select(p => "+ " + p));
            sb.AppendLine($"{s.Section}: +{s.Added} -{s.Removed} ~{s.Changed} {string.Join(" ", sample)}".TrimEnd());
        }
        return sb.ToString();
    }
}
