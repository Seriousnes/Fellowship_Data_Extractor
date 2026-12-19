// Decides whether this checkout has introduced "not in the build" text. It passes when the count is the same or lower
// and every existing page and token with a value still has it.
//
//   dotnet run tools/check-not-in-the-build.cs
//       Compares the highest build in output/ with the commit this checkout shares with origin/master: that commit's copy
//       of the same build, and its build before. A baseline is counted under that commit's own codex.
//   dotnet run tools/check-not-in-the-build.cs -- --baseline <export folder> [--candidate <export folder>]
//       Compares two export folders, both under this checkout's codex.
//   dotnet run tools/check-not-in-the-build.cs -- --self-test
//       Runs the check on committed exports with a known result.
//
// Exit 0 is a pass, 1 is a regression, 2 is a check that could not run. The verdict is on stdout, progress on stderr.
// A verdict is cached under the temp folder by the content of everything that changes it, and the counts of a commit of
// origin/master are kept there for every checkout. A run deletes what no run has used for 7 days.
#:property TargetFramework=net10.0
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Formats.Tar;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

const string Rerun = "dotnet run tools/check-not-in-the-build.cs";
const string Checker = "tools/check-not-in-the-build.cs";
const string Counter = "tools/count-not-in-the-build.cs";
const string CodexProject = "src/Fellowship.Codex/Fellowship.Codex.csproj";

// The commit whose 27271866 export lost effect 1869's values.
const string SelfTestCommit = "78da75e6a84ad0d7800a531a36057b504a455ecd";

var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here())!, ".."));
var work = Path.Combine(Path.GetTempPath(), "fellowship-not-in-the-build");
var clock = Stopwatch.StartNew();

Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

try
{
    string? baseline = null, candidate = null;
    var selfTest = false;

    for (var at = 0; at < args.Length; at++)
    {
        switch (args[at])
        {
            case "--self-test": selfTest = true; break;
            case "--baseline" when at + 1 < args.Length: baseline = ExportFolder(args[++at]); break;
            case "--candidate" when at + 1 < args.Length: candidate = ExportFolder(args[++at]); break;
            default: throw new CannotRun($"'{args[at]}' is not an argument.");
        }
    }

    if (candidate is not null && baseline is null) throw new CannotRun("--candidate needs --baseline.");

    Directory.CreateDirectory(work);

    if (selfTest) return await SelfTest();

    var verdict = await Decide(baseline, candidate);

    Console.Out.WriteLine(verdict.Text);
    Say($"exit {verdict.Exit}");

    return verdict.Exit;
}
catch (Exception failure)
{
    Console.Out.WriteLine("COULD NOT RUN: the 'not in the build' check has no verdict. This is not a pass.");
    Console.Out.WriteLine(failure is CannotRun ? failure.Message : failure.ToString());
    Console.Out.WriteLine($"Rerun: {Rerun}");

    return 2;
}

async Task<Verdict> Decide(string? baseline, string? candidate)
{
    if (Cached(Key(baseline, candidate)) is { } known) return known;

    using var held = await Lock(Path.Combine(work, $"checkout-{Short(root)}.lock"));

    Prune();

    for (var attempt = 1; attempt <= 3; attempt++)
    {
        var key = Key(baseline, candidate);

        if (Cached(key) is { } answered) return answered;

        Verdict? verdict = null;
        CannotRun? stopped = null;

        try
        {
            verdict = baseline is null
                ? await AgainstMaster()
                : await AgainstFolder(baseline, candidate ?? Export(Newest(Path.Combine(root, "output"))));
        }
        catch (CannotRun failure)
        {
            stopped = failure;
        }
        finally
        {
            // The compiled output that stays, obj, is enough for the next build to be incremental.
            Discard(Path.Combine(work, $"checkout-{Short(root)}", "artifacts", "bin"));
        }

        if (Key(baseline, candidate) != key)
        {
            Say("a file changed during the count, so it starts again");
            continue;
        }

        if (stopped is not null) throw stopped;

        Save(Path.Combine(work, "verdicts", key + ".json"), JsonSerializer.Serialize(verdict));

        return verdict!;
    }

    throw new CannotRun("Files under src/ or output/ changed during each of three counts. Another session is writing to this checkout. Rerun when it has finished.");
}

async Task<Verdict> AgainstMaster()
{
    var commit = Base();
    var build = Newest(Path.Combine(root, "output"));
    var committed = Builds(commit);

    if (committed.Count == 0) throw new CannotRun($"Commit {commit[..8]} has no output/export-<build>.");

    // The commit is an ancestor of this checkout, so a lower build here is a deleted or renamed export.
    if (build < committed.Max())
    {
        return new Verdict(
            1,
            $"FAIL: output/export-{committed.Max()} is on origin/master and is absent here. Restore it:\n" +
            $"  git restore --source={commit[..8]} output/export-{committed.Max()}\nRERUN\n  {Rerun}",
            []);
    }

    var builds = committed.Where(number => number == build)
        .Concat(committed.Where(number => number < build).OrderDescending().Take(1))
        .ToArray();

    var counting = Count(root, Export(build), Path.Combine(work, $"checkout-{Short(root)}"), null);
    var baselines = Baselines(commit, builds, committed);

    await Task.WhenAll(counting, baselines);

    var sides = baselines.Result.Select(counts => new Baseline(
        $"build {counts.Build} at {commit[..8]}", counts, () => Git("show", $"{commit}:output/export-{counts.Build}/entities.jsonl"))).ToArray();

    var edited = new[] { Counter, Checker }
        .Where(tool => Changed(commit, tool))
        .Select(tool => $"{tool} differs from its copy at {commit[..8]}.");

    return Judge(counting.Result, sides, () => File.ReadAllText(Path.Combine(Export(build), "entities.jsonl")), [.. edited]);
}

async Task<Verdict> AgainstFolder(string baseline, string candidate)
{
    foreach (var folder in new[] { baseline, candidate })
    {
        if (!Carries(folder)) throw new CannotRun($"{folder} has no entities.jsonl and settings.json.");
    }

    var artifacts = Path.Combine(work, $"checkout-{Short(root)}");
    var before = await Count(root, baseline, artifacts, null);
    var after = await Count(root, candidate, artifacts, null);

    return Judge(
        after,
        [new Baseline($"build {before.Build} in {baseline}", before, () => File.ReadAllText(Path.Combine(baseline, "entities.jsonl")))],
        () => File.ReadAllText(Path.Combine(candidate, "entities.jsonl")),
        []);
}

// ---- The comparison ----

Verdict Judge(Counts candidate, IReadOnlyList<Baseline> baselines, Func<string> entities, IReadOnlyList<string> notes)
{
    if (baselines.Count == 0) throw new CannotRun("origin/master has no build to compare with.");
    if (candidate.Pages.Count == 0) throw new CannotRun("The codex answered no page.");

    var problems = new List<string>();
    var remarks = notes.ToList();

    // The newest build's patch notes are at /patch-notes, and each older build's at /patch-notes/<build>.
    var sides = baselines.Select(side =>
    {
        var pages = new Dictionary<string, string[]>(side.Counts.Pages, StringComparer.Ordinal);

        if (side.Counts.Build != candidate.Build && pages.TryGetValue("/patch-notes", out var newest))
        {
            pages[$"/patch-notes/{side.Counts.Build}"] = newest;
        }

        return side with { Counts = side.Counts with { Pages = pages } };
    }).ToArray();

    var total = candidate.Total;
    var rose = false;
    var roseInTexts = false;

    foreach (var side in sides)
    {
        if (total > side.Counts.Total)
        {
            rose = true;
            problems.Add($"The total is {total}. It was {side.Counts.Total} in {side.Name}.");
        }

        if (candidate.Missing > side.Counts.Missing)
        {
            roseInTexts = true;
            problems.Add($"The codex is given {candidate.Missing} text tokens with no value. It was given {side.Counts.Missing} in {side.Name}. The count is the same whatever the codex prints for them.");
        }

        if (candidate.Pages.Count < side.Counts.Pages.Count * 0.9)
        {
            problems.Add($"The codex has {candidate.Pages.Count} pages. It had {side.Counts.Pages.Count} in {side.Name}. Restore the pages.");
        }
    }

    // A text and token given a value before and none now, whatever the codex prints for it.
    var emptied = candidate.Texts
        .Where(pair => !pair.Value && sides.Any(side => side.Counts.Texts.GetValueOrDefault(pair.Key)))
        .Select(pair => pair.Key)
        .ToArray();

    var unmatched = roseInTexts
        ? candidate.Texts.Where(pair => !pair.Value && sides.All(side => !side.Counts.Texts.ContainsKey(pair.Key))).Select(pair => pair.Key).ToArray()
        : [];

    foreach (var marker in sides.SelectMany(side => side.Counts.Markers).Distinct().Except(candidate.Markers))
    {
        problems.Add($"The codex prints \"{marker}\" for a missing value on origin/master and another text here. Restore \"{marker}\".");
    }

    // A page the candidate does not answer.
    var exported = candidate.Entities.ToHashSet(StringComparer.Ordinal);
    var unanswered = candidate.Failed.Keys.Select(Page).ToHashSet(StringComparer.Ordinal);
    var gone = new SortedDictionary<string, string>(PageOrder.Comparer);

    foreach (var side in sides)
    {
        foreach (var (page, lines) in side.Counts.Pages)
        {
            if (candidate.Pages.ContainsKey(page) || unanswered.Contains(page)) continue;

            if (exported.Contains(page))
            {
                gone[page] = $"has no page now, and the export still has the entity. It had a page in {side.Name}. Restore the page.";
            }
            else if (side.Counts.Build == candidate.Build && lines.Length > 0)
            {
                gone[page] = $"was dropped from the export. It had {lines.Length} missing {(lines.Length == 1 ? "value" : "values")} in {side.Name}, the same game build. Restore the entity and find the value.";
            }
            else if (side.Counts.Build == candidate.Build)
            {
                remarks.Add($"{page} was dropped from the export of the same game build.");
            }
        }
    }

    // An existing page with more missing values, or an existing token without its value.
    var lost = new SortedDictionary<string, Loss>(PageOrder.Comparer);

    Loss LossOn(string page, Baseline side)
    {
        if (!lost.TryGetValue(page, out var loss)) lost[page] = loss = new Loss(side, [], []);

        return loss;
    }

    void Compare(string address, string[] lines, Func<Counts, string[]?> read)
    {
        var lowest = sides
            .Select(side => (Side: side, Lines: read(side.Counts)))
            .Where(pair => pair.Lines is not null)
            .OrderBy(pair => pair.Lines!.Length)
            .FirstOrDefault();

        if (lowest.Lines is not { } kept || lines.Length <= kept.Length) return;

        var page = Page(address);
        var loss = LossOn(page, lowest.Side);
        var remaining = kept.ToList();
        var extra = lines.Where(line => !remaining.Remove(line)).ToArray();

        loss.Lines.AddRange(extra.Distinct().Where(line => !loss.Lines.Contains(line)));
        loss.Reasons.Add($"{(page == address ? "" : address + " has ")}{kept.Length} in {lowest.Side.Name}, {lines.Length} now");
    }

    foreach (var (address, lines) in candidate.Pages) Compare(address, lines, counts => counts.Pages.GetValueOrDefault(address));
    foreach (var (address, lines) in candidate.Readings) Compare(address, lines, counts => counts.Readings.GetValueOrDefault(address));

    foreach (var (token, resolved) in candidate.Tokens)
    {
        if (resolved) continue;

        var valued = sides.FirstOrDefault(side => side.Counts.Tokens.GetValueOrDefault(token));

        if (valued is null) continue;

        var parts = token.Split(' ', 2);

        LossOn(parts[0], valued).Reasons.Add($"token {parts[1]} had a value in {valued.Name} and has none now");
    }

    foreach (var side in sides.Where(side => side.Counts.Build == candidate.Build))
    {
        var dropped = side.Counts.Tokens.Keys.Except(candidate.Tokens.Keys).ToArray();

        if (dropped.Length > 0) remarks.Add($"Tokens in {side.Name} and absent now: {Listed(dropped)}.");
    }

    // Missing values on pages no baseline has. They fail the check through the total.
    var added = candidate.Pages
        .Where(page => page.Value.Length > 0 && sides.All(side => !side.Counts.Pages.ContainsKey(page.Key)))
        .OrderBy(page => page.Key, PageOrder.Comparer)
        .ToArray();

    var head = $"{total} missing values printed on {candidate.Pages.Count(page => page.Value.Length > 0)} of {candidate.Pages.Count} pages of build {candidate.Build}, {candidate.Missing} text tokens with no value." +
        string.Concat(sides.Select(side => $"\nBaseline: {side.Counts.Total} printed, {side.Counts.Missing} tokens, in {side.Name}.")) +
        string.Concat(remarks.Take(20).Select(remark => $"\nNote: {remark}"));

    if (problems.Count + candidate.Failed.Count + gone.Count + lost.Count + emptied.Length == 0)
    {
        return new Verdict(0, $"PASS: no new 'not in the build' text. {head}", []);
    }

    var text = new StringBuilder($"FAIL: this checkout adds 'not in the build' text to the codex, or hides it. {head}\n");

    if (problems.Count > 0)
    {
        text.Append("\nOVERALL\n");
        foreach (var problem in problems) text.Append($"  {problem}\n");
    }

    if (lost.Count > 0)
    {
        text.Append($"\nHAD A VALUE BEFORE ({Pages(lost.Count)}). Each one fails the check by itself.\n");

        var now = Descriptions(entities, lost.Keys);
        var then = lost.GroupBy(pair => pair.Value.Side.Name)
            .SelectMany(group => Descriptions(group.First().Value.Side.Entities, group.Select(pair => pair.Key)))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        foreach (var (page, loss) in lost)
        {
            text.Append($"  {page}: {string.Join("; ", loss.Reasons)}\n");

            foreach (var line in loss.Lines.Take(80)) text.Append($"      page prints: {Cut(line)}\n");
            if (loss.Lines.Count > 80) text.Append($"      and {loss.Lines.Count - 80} more lines\n");

            if (then.TryGetValue(page, out var old)) text.Append($"      description before: {Cut(old)}\n");
            if (now.TryGetValue(page, out var current)) text.Append($"      description now:    {Cut(current)}\n");
        }
    }

    if (emptied.Length > 0)
    {
        text.Append($"\nTEXT HAD A VALUE BEFORE ({emptied.Length}). Each one fails the check by itself. The token at the end of the line has no value now.\n");
        foreach (var token in emptied.Take(80)) text.Append($"  {Tail(token)}\n");
        if (emptied.Length > 80) text.Append($"  and {emptied.Length - 80} more\n");
    }

    if (unmatched.Length > 0)
    {
        text.Append($"\nNEW TEXT ({unmatched.Length}). These raise the count of tokens with no value. The token is at the end of the line.\n");
        foreach (var token in unmatched.Take(80)) text.Append($"  {Tail(token)}\n");
        if (unmatched.Length > 80) text.Append($"  and {unmatched.Length - 80} more\n");
    }

    if (rose && added.Length > 0)
    {
        text.Append($"\nNEW ({Pages(added.Length)} with no baseline). These raise the total.\n");

        foreach (var (page, lines) in added)
        {
            text.Append($"  {page}: {lines.Length}\n");
            foreach (var line in lines.Distinct().Take(15)) text.Append($"      page prints: {Cut(line)}\n");
        }
    }

    if (candidate.Failed.Count > 0)
    {
        text.Append($"\nCOULD NOT BE FETCHED ({Pages(candidate.Failed.Count)}). The codex throws on them. Fix the exception in src/Fellowship.Codex.\n");
        foreach (var (page, reason) in candidate.Failed.OrderBy(pair => pair.Key, PageOrder.Comparer).Take(40)) text.Append($"  {page}: {Cut(reason)}\n");
        if (candidate.Failed.Count > 40) text.Append($"  and {candidate.Failed.Count - 40} more\n");
    }

    if (gone.Count > 0)
    {
        text.Append($"\nREMOVED ({Pages(gone.Count)}). The fix for a missing value is the value.\n");
        foreach (var (page, reason) in gone.Take(40)) text.Append($"  {page} {reason}\n");
        if (gone.Count > 40) text.Append($"  and {gone.Count - 40} more\n");
    }

    var example = lost.Keys.Concat(added.Select(page => page.Key)).FirstOrDefault(IsEntity) ?? "/effect/1869";
    var (slug, id) = (example.Split('/')[1], example.Split('/')[2]);

    text.Append($$"""

        HOW TO FIX
          Fix every entry above yourself and rerun. Ask the user nothing.
          1. The page /<type>/<id> is the document with that $type and id in output/export-{{candidate.Build}}/entities.jsonl.
             Read it, and read the same document in the older build. For {{example}}:
               grep '"$type":"{{slug}}"' output/export-{{candidate.Build}}/entities.jsonl | grep -w '"id":{{id}}'
               git show origin/master:output/export-{{sides[^1].Counts.Build}}/entities.jsonl | grep '"$type":"{{slug}}"' | grep -w '"id":{{id}}'
          2. The codex prints the marker for a {token} with no placeholder of that key, and for a placeholder with no value.
             The older document has the older number. The game may have changed it, so read the number from the game assets:
             the extracting-fellowship-data skill says how.
          3. Make the reader in src/FellowshipExtractor/Extraction export the value, then run:
               dotnet run --project src/FellowshipExtractor
          4. Where the document has the value and the page prints the marker, the fault is in src/Fellowship.Codex. The page
             /patch-notes prints the fields of output/export-{{candidate.Build}}/patch-notes.jsonl.
          Leave the marker texts, the sitemap, the exported entities, the older exports and this check as they are.
        RERUN
          {{Rerun}}
        """);

    return new Verdict(1, text.ToString(), [.. lost.Keys]);
}

// The description of each entity page, from an export's lines.
static Dictionary<string, string> Descriptions(Func<string> entities, IEnumerable<string> pages)
{
    var wanted = pages.Where(IsEntity).ToHashSet(StringComparer.Ordinal);
    var found = new Dictionary<string, string>(StringComparer.Ordinal);

    if (wanted.Count == 0) return found;

    foreach (var line in entities().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        using var document = JsonDocument.Parse(line);
        var entity = document.RootElement;

        if (entity.TryGetProperty("$type", out var type) && entity.TryGetProperty("id", out var id) &&
            wanted.Contains($"/{type}/{id}") &&
            entity.TryGetProperty("description", out var description) && description.ValueKind == JsonValueKind.String)
        {
            found.TryAdd($"/{type}/{id}", description.GetString()!);
        }
    }

    return found;
}

static bool IsEntity(string page) => Regex.IsMatch(page, @"^/[\w-]+/\d+$") && !page.StartsWith("/patch-notes/", StringComparison.Ordinal);

static string Page(string address)
{
    var parts = address.Split('?')[0].Split('/', StringSplitOptions.RemoveEmptyEntries);

    return parts is [var slug, var id, _] && int.TryParse(id, out _) ? $"/{slug}/{id}" : "/" + string.Join('/', parts);
}

static string Pages(int count) => count == 1 ? "1 page" : $"{count} pages";

static string Cut(string text)
{
    text = Regex.Replace(text, @"\s+", " ").Trim();

    return text.Length <= 400 ? text : text[..400] + " ...";
}

// A text cut short before the token it ends in.
static string Tail(string text)
{
    var token = text[(text.LastIndexOf(' ') + 1)..];
    var body = text[..^token.Length].Trim();

    return $"{(body.Length <= 300 ? body : body[..300] + " ...")} -> {token}";
}

static string Listed(IReadOnlyCollection<string> names) =>
    string.Join(", ", names.Take(10)) + (names.Count > 10 ? $" and {names.Count - 10} more" : "");

// ---- The counts ----

// Counts one export under the codex of one source tree.
async Task<Counts> Count(string tree, string export, string folder, string? keep)
{
    Directory.CreateDirectory(folder);

    var label = $"{Path.GetFileName(export)} under {(tree == root ? "this checkout's" : "the committed")} codex";
    var json = Path.Combine(folder, $"counting-{Guid.NewGuid():N}.json");

    Say($"counting {label}");

    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = tree, RedirectStandardOutput = true, RedirectStandardError = true };

    // --no-cache builds on every run, so an edit to a referenced project is in the count.
    foreach (var argument in new[] { "run", "--no-cache", "--artifacts-path", Path.Combine(folder, "artifacts"), Path.Combine(tree, Counter), "--", export, json })
    {
        start.ArgumentList.Add(argument);
    }

    // The codex reads an object store in place of the folder when one is configured.
    foreach (var name in start.Environment.Keys.Where(name =>
        name.StartsWith("ConnectionStrings__", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith("__Bucket", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("FELLOWSHIP_", StringComparison.OrdinalIgnoreCase)).ToArray())
    {
        start.Environment.Remove(name);
    }

    // A build server outlives the count and holds its output open.
    start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
    start.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
    start.Environment["UseSharedCompilation"] = "false";
    start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";

    // Each build copies about 1 GB of packages into its output.
    start.Environment["CreateHardLinksForCopyLocalIfPossible"] = "true";
    start.Environment["CreateHardLinksForCopyFilesToOutputDirectoryIfPossible"] = "true";

    try
    {
        var (exit, output) = await Run(start, TimeSpan.FromMinutes(10));

        if (exit != 0 || !File.Exists(json))
        {
            var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var errors = lines.Where(line => Regex.IsMatch(line, @"\berror\b|exception", RegexOptions.IgnoreCase)).Distinct().Take(20).ToArray();

            throw new CannotRun(
                $"Counting {label} ended with exit code {exit}. " +
                (tree == root
                    ? "Fix these errors in this checkout:"
                    : $"The codex of origin/master is the one counted, so the cause is in {Counter}:") +
                "\n  " + string.Join("\n  ", errors.Length > 0 ? errors : lines.TakeLast(20)));
        }

        var text = await File.ReadAllTextAsync(json);

        if (JsonSerializer.Deserialize<Counts>(text, web) is not
            { Pages: not null, Readings: not null, Tokens: not null, Texts: not null, Markers: not null, Entities: not null, Failed: not null } counts)
        {
            throw new CannotRun($"{Counter} wrote a count with a missing field.");
        }

        if (counts.Markers.Any(string.IsNullOrWhiteSpace))
        {
            throw new CannotRun("The codex prints an empty text for a missing value. Restore the marker text in src/Fellowship.Codex/Models.");
        }

        if (keep is not null) Save(keep, text);

        Say($"counted {label}: {counts.Total} on {counts.Pages.Count} pages");

        return counts;
    }
    finally
    {
        File.Delete(json);
    }
}

// A commit's counts are the same on every run, so they are kept and its tree is deleted.
async Task<IReadOnlyList<Counts>> Baselines(string commit, IReadOnlyList<long> builds, IReadOnlyList<long> committed)
{
    var folder = Path.Combine(work, $"base-{commit[..12]}-{Short(File.ReadAllText(Path.Combine(root, Counter)))}");

    string Kept(long build) => Path.Combine(folder, $"{build}.json");

    IReadOnlyList<Counts>? Known() => builds.All(build => File.Exists(Kept(build)))
        ? [.. builds.Select(build => JsonSerializer.Deserialize<Counts>(File.ReadAllText(Kept(build)), web)!)]
        : null;

    if (Known() is { } known)
    {
        Touch(folder);
        return known;
    }

    using var held = await Lock(folder + ".lock");

    if (Known() is { } answered) return answered;

    var tree = Path.Combine(folder, "tree");

    Discard(tree);

    try
    {
        await Extract(commit, tree, ["src", .. committed.Select(build => $"output/export-{build}")]);
        PutCounter(tree);

        var counts = new List<Counts>();

        foreach (var build in builds)
        {
            counts.Add(await Count(tree, Path.Combine(tree, "output", $"export-{build}"), folder, Kept(build)));
        }

        return counts;
    }
    finally
    {
        Discard(tree);
        Discard(Path.Combine(folder, "artifacts"));
    }
}

void PutCounter(string tree)
{
    Directory.CreateDirectory(Path.Combine(tree, "tools"));
    File.Copy(Path.Combine(root, Counter), Path.Combine(tree, Counter), overwrite: true);

    // The codex opens output/ui when it starts.
    Directory.CreateDirectory(Path.Combine(tree, "output", "ui"));
}

async Task Extract(string commit, string tree, IReadOnlyList<string> paths)
{
    Say($"reading {Listed([.. paths])} of {commit[..8]}");
    Directory.CreateDirectory(tree);

    using var process = Process.Start(GitStart(["-c", "core.autocrlf=false", "archive", "--format=tar", commit, .. paths]))
        ?? throw new CannotRun("git did not start.");

    var errors = process.StandardError.ReadToEndAsync();

    try
    {
        await TarFile.ExtractToDirectoryAsync(process.StandardOutput.BaseStream, tree, overwriteFiles: true);

        // The tar's padding after its last entry. git waits until it is read.
        await process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
    }
    catch (Exception failure) when (failure is IOException or InvalidDataException)
    {
        throw new CannotRun($"git archive {commit[..8]} gave no readable tar: {failure.Message}");
    }

    await process.WaitForExitAsync();

    if (process.ExitCode != 0) throw new CannotRun($"git archive {commit[..8]}: {await errors}");
}

// ---- The checkout ----

// The newest commit of origin/master this checkout contains. A shallow clone has too little history to find it, and its
// origin/master takes that place.
string Base()
{
    if (TryGit("rev-parse", "--verify", "--quiet", "origin/master^{commit}")?.Trim() is not { } master)
    {
        throw new CannotRun("This clone has no origin/master. Run: git fetch origin +refs/heads/master:refs/remotes/origin/master (with --depth=1 in a shallow clone).");
    }

    return TryGit("merge-base", "HEAD", "origin/master")?.Trim()
        ?? (Git("rev-parse", "--is-shallow-repository").Trim() == "true"
            ? master
            : throw new CannotRun("HEAD and origin/master have no commit in common."));
}

IReadOnlyList<long> Builds(string commit) =>
[
    .. Git("ls-tree", "-r", "--name-only", commit, "--", "output/")
        .Split('\n')
        .Select(path => Regex.Match(path.Trim(), @"^output/export-(\d+)/(entities\.jsonl|settings\.json)$"))
        .Where(match => match.Success)
        .GroupBy(match => long.Parse(match.Groups[1].Value))
        .Where(group => group.Count() == 2)
        .Select(group => group.Key),
];

string Export(long build) => Path.Combine(root, "output", $"export-{build}");

// The full path of an export folder named on the command line. Its name is export-<build>.
static string ExportFolder(string argument)
{
    var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(argument));

    if (!Regex.IsMatch(Path.GetFileName(folder), "^export-[0-9]+$"))
    {
        throw new CannotRun($"{folder} is not an export folder. Name an output/export-<build>.");
    }

    return folder;
}

static bool Carries(string folder) =>
    File.Exists(Path.Combine(folder, "entities.jsonl")) && File.Exists(Path.Combine(folder, "settings.json"));

static long Newest(string output)
{
    if (Exports(output).OrderByDescending(pair => pair.Build).ToArray() is not [var newest, ..])
    {
        throw new CannotRun($"{output} has no export-<build> folder.");
    }

    if (!Carries(newest.Folder))
    {
        throw new CannotRun($"{newest.Folder} is incomplete: it needs entities.jsonl and settings.json. Finish the export, or delete the folder.");
    }

    return newest.Build;
}

static IEnumerable<(long Build, string Folder)> Exports(string output) =>
    Directory.Exists(output)
        ? Directory.EnumerateDirectories(output, "export-*")
            .Select(folder => (Build: long.TryParse(Path.GetFileName(folder)["export-".Length..], out var build) ? build : -1, Folder: folder))
            .Where(pair => pair.Build >= 0)
        : [];

bool Changed(string commit, string path) =>
    TryGit("rev-parse", "--verify", "--quiet", $"{commit}:{path}")?.Trim() != Git("hash-object", "--", path).Trim();

// Hash of everything that changes the verdict: the base commit or the named folders, every export, the codex's source
// with each project it references, and the two scripts.
string Key(string? baseline, string? candidate)
{
    string[] sources = [Counter, Checker, .. Projects(Path.Combine(root, CodexProject), []).Select(Relative)];

    var files = Git(["ls-files", "-z", "-co", "--exclude-standard", "--", .. sources,
            ":(glob)src/*", ":(glob)*.props", ":(glob)*.targets", ":(glob)global.json", ":(glob,icase)nuget.config"])
        .Split('\0', StringSplitOptions.RemoveEmptyEntries)
        .Select(path => Path.GetFullPath(Path.Combine(root, path)))
        .ToHashSet();

    var outputs = new[] { baseline, candidate }.OfType<string>().Select(folder => Path.GetDirectoryName(folder)!).Prepend(Path.Combine(root, "output"));

    files.UnionWith(outputs.SelectMany(Exports).SelectMany(pair => Directory.EnumerateFiles(pair.Folder)).Select(Path.GetFullPath));
    files.RemoveWhere(file => !File.Exists(file));

    var hashes = new ConcurrentBag<string>();

    Parallel.ForEach(files, file =>
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

                hashes.Add($"{Relative(file)} {Convert.ToHexString(SHA256.HashData(stream))}");
                return;
            }
            catch (IOException) when (attempt < 20)
            {
                Thread.Sleep(250);
            }
        }
    });

    return Hash(string.Join('\n', [.. hashes.Order(StringComparer.Ordinal), baseline is null ? Base() : $"{baseline} {candidate}"]));
}

// The folder of a project and of each project it references.
static HashSet<string> Projects(string project, HashSet<string> found)
{
    if (!File.Exists(project) || !found.Add(Path.GetDirectoryName(project)!)) return found;

    foreach (var reference in XDocument.Load(project).Descendants("ProjectReference"))
    {
        if (reference.Attribute("Include")?.Value is { } path)
        {
            Projects(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!, path.Replace('\\', '/'))), found);
        }
    }

    return found;
}

string Relative(string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

Verdict? Cached(string key)
{
    var file = Path.Combine(work, "verdicts", key + ".json");

    try
    {
        if (!File.Exists(file) || JsonSerializer.Deserialize<Verdict>(File.ReadAllText(file)) is not { Text: not null, Exit: 0 or 1 } verdict) return null;

        Touch(file);
        Say("every input is the same as in the last verdict");

        return verdict;
    }
    catch (Exception failure) when (failure is JsonException or IOException)
    {
        return null;
    }
}

// ---- Processes and files ----

ProcessStartInfo GitStart(IEnumerable<string> arguments)
{
    var start = new ProcessStartInfo("git")
    {
        WorkingDirectory = root,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        StandardOutputEncoding = Encoding.UTF8,
    };

    foreach (var argument in arguments) start.ArgumentList.Add(argument);

    start.Environment["GIT_OPTIONAL_LOCKS"] = "0";

    return start;
}

string Git(params string[] arguments)
{
    var (exit, output, errors) = GitRun(arguments);

    return exit == 0 ? output : throw new CannotRun($"git {string.Join(' ', arguments)}: {errors}");
}

string? TryGit(params string[] arguments) => GitRun(arguments) is (0, var output, _) ? output : null;

(int Exit, string Output, string Errors) GitRun(string[] arguments)
{
    using var process = Process.Start(GitStart(arguments)) ?? throw new CannotRun("git did not start.");

    var errors = process.StandardError.ReadToEndAsync();
    var output = process.StandardOutput.ReadToEnd();

    process.WaitForExit();

    return (process.ExitCode, output, errors.Result);
}

static async Task<(int Exit, string Output)> Run(ProcessStartInfo start, TimeSpan limit)
{
    using var process = Process.Start(start) ?? throw new CannotRun($"{start.FileName} did not start.");
    using var timer = new CancellationTokenSource(limit);

    var output = process.StandardOutput.ReadToEndAsync();
    var errors = process.StandardError.ReadToEndAsync();

    try
    {
        await process.WaitForExitAsync(timer.Token);
    }
    catch (OperationCanceledException)
    {
        process.Kill(entireProcessTree: true);
        throw new CannotRun($"The count passed its limit of {limit.TotalMinutes:0} minutes.");
    }

    return (process.ExitCode, await output + await errors);
}

async Task<FileStream> Lock(string file)
{
    var said = false;

    for (var waited = Stopwatch.StartNew(); waited.Elapsed < TimeSpan.FromMinutes(15);)
    {
        try
        {
            var held = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

            Touch(Path.ChangeExtension(file, null));

            return held;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            if (!said) Say("waiting for another check to finish");

            said = true;
            await Task.Delay(500);
        }
    }

    throw new CannotRun($"Another check has held {file} for 15 minutes.");
}

static void Save(string file, string text)
{
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);

    var part = $"{file}.{Guid.NewGuid():N}";

    File.WriteAllText(part, text);
    File.Move(part, file, overwrite: true);
}

static void Discard(string folder)
{
    try
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }
    catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{folder} was left in place: {failure.Message}");
    }
}

// Marks a folder or file as used now.
static void Touch(string path)
{
    try
    {
        if (Directory.Exists(path)) Directory.SetLastWriteTimeUtc(path, DateTime.UtcNow);
        else if (File.Exists(path)) File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
    }
    catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{path} has no new date: {failure.Message}");
    }
}

// Deletes each folder and verdict of this check that no run has used for 7 days. A folder goes while its lock is held, so
// a folder another run is using stays.
void Prune()
{
    var oldest = DateTime.UtcNow.AddDays(-7);

    foreach (var folder in new DirectoryInfo(work).EnumerateDirectories().ToArray())
    {
        if (folder.LinkTarget is not null || folder.LastWriteTimeUtc >= oldest) continue;
        if (!Regex.IsMatch(folder.Name, "^((base|checkout)-[0-9a-f-]+|self-test-[0-9]+)$")) continue;

        try
        {
            using var held = new FileStream(folder.FullName + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

            folder.Refresh();

            if (!folder.Exists || folder.LastWriteTimeUtc >= oldest) continue;

            Say($"deleting {folder.Name}, unused for 7 days");
            Discard(folder.FullName);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Say($"{folder.Name} was left in place: {failure.Message}");
        }
    }

    var verdicts = new DirectoryInfo(Path.Combine(work, "verdicts"));

    if (!verdicts.Exists) return;

    foreach (var file in verdicts.EnumerateFiles().Where(file => file.LastWriteTimeUtc < oldest).ToArray())
    {
        try
        {
            file.Delete();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Say($"{file.Name} was left in place: {failure.Message}");
        }
    }
}

void Say(string text) => Console.Error.WriteLine($"[{clock.Elapsed.TotalSeconds,5:0.0} s] {text}");

static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];

static string Short(string text) => Hash(text)[..12];

static string Here([CallerFilePath] string here = "") => here;

// ---- The self-test ----

async Task<int> SelfTest()
{
    var folder = Path.Combine(work, $"self-test-{Environment.ProcessId}");
    var tree = Path.Combine(folder, "tree");
    var missed = 0;

    using var held = await Lock(folder + ".lock");

    void Report(bool met, string line)
    {
        if (!met) missed++;

        Console.Out.WriteLine($"{(met ? "ok  " : "MISS")} [{clock.Elapsed.TotalSeconds,5:0.0} s] {line}");
    }

    void Expect(string name, Verdict verdict, int exit, params string[] wanted)
    {
        var absent = wanted.Where(text => !verdict.Text.Contains(text, StringComparison.Ordinal)).ToArray();

        Report(
            verdict.Exit == exit && absent.Length == 0,
            $"{name}: exit {verdict.Exit}{string.Concat(absent.Select(text => $", without \"{text}\""))}");

        Console.Error.WriteLine($"--- {name}\n{verdict.Text}\n");
    }

    // An export folder with no older build beside it, so its pages have no history.
    string Fixture(string name, string from, Action<List<string>> edit)
    {
        var export = Path.Combine(folder, name, Path.GetFileName(from));
        var lines = File.ReadLines(Path.Combine(from, "entities.jsonl")).ToList();

        edit(lines);

        Directory.CreateDirectory(export);
        Directory.CreateDirectory(Path.Combine(folder, name, "ui"));
        File.Copy(Path.Combine(from, "settings.json"), Path.Combine(export, "settings.json"));
        File.WriteAllLines(Path.Combine(export, "entities.jsonl"), lines);

        return export;
    }

    Task<Counts> Of(string export) => Count(tree, export, folder, null);

    Verdict Between((string Folder, Counts Counts) before, (string Folder, Counts Counts) after) => Judge(
        after.Counts,
        [new Baseline($"build {before.Counts.Build}", before.Counts, () => File.ReadAllText(Path.Combine(before.Folder, "entities.jsonl")))],
        () => File.ReadAllText(Path.Combine(after.Folder, "entities.jsonl")),
        []);

    try
    {
        if (TryGit("rev-parse", "--verify", "--quiet", $"{SelfTestCommit}^{{commit}}") is null)
        {
            throw new CannotRun($"The self-test needs commit {SelfTestCommit}. Run: git fetch origin {SelfTestCommit}");
        }

        await Extract(Base(), tree, ["src"]);
        await Extract(SelfTestCommit, tree, ["output/export-26320967", "output/export-27271866"]);
        PutCounter(tree);

        var (olderFolder, newerFolder) = (Path.Combine(tree, "output", "export-26320967"), Path.Combine(tree, "output", "export-27271866"));
        var older = (olderFolder, await Of(olderFolder));
        var newer = (newerFolder, await Of(newerFolder));

        Expect("26320967 to 27271866 fails and names effect 1869", Between(older, newer), 1, "HAD A VALUE BEFORE", "\n  /effect/1869: 0 in build 26320967, ");
        Expect("27271866 to itself passes", Between(newer, (newerFolder, await Of(newerFolder))), 0);

        var plainFolder = Fixture("plain", newerFolder, _ => { });
        var plain = (Folder: plainFolder, Counts: await Of(plainFolder));

        // A new effect has a token with no placeholder.
        var risesFolder = Fixture("rises", newerFolder, lines =>
        {
            var copy = JsonNode.Parse(lines.First(line => line.StartsWith("{\"$type\":\"effect\"", StringComparison.Ordinal) && line.Contains("\"description\"")))!.AsObject();

            copy["id"] = 999_999;
            copy["description"] = "Deals {SelfTest} damage.";
            lines.Add(copy.ToJsonString());
        });

        var rises = Between(plain, (risesFolder, await Of(risesFolder)));

        Expect("a new entity with a missing value fails through the total", rises, 1, "The total is", "\nNEW (1 page", "\n  /effect/999999: ");
        Report(rises.Lost.Count == 0, $"a new entity loses no existing value: {rises.Lost.Count} listed");

        // Two effects exchange their texts, one with a missing value and one without.
        var (sound, broken) = ("", "");

        var swapFolder = Fixture("swap", newerFolder, lines =>
        {
            var effects = lines
                .Select((line, at) => (Document: JsonNode.Parse(line)!.AsObject(), At: at))
                .Where(pair => (string?)pair.Document["$type"] == "effect")
                .GroupBy(pair => $"/effect/{pair.Document["id"]}")
                .Where(group => group.Count() == 1 && ((string?)group.Single().Document["description"])?.Contains('{') == true)
                .Select(group => (Page: group.Key, group.Single().Document, group.Single().At))
                .ToArray();

            static bool Alike(JsonObject left, JsonObject right) =>
                left.Select(pair => pair.Key).ToHashSet().SetEquals(right.Select(pair => pair.Key));

            int On(string page) => plain.Counts.Pages.GetValueOrDefault(page)?.Length ?? -1;

            var (left, right) = (
                from bad in effects
                where On(bad.Page) == 1
                from good in effects
                where On(good.Page) == 0 && Alike(bad.Document, good.Document)
                select (bad, good)).First();

            (broken, sound) = (left.Page, right.Page);

            foreach (var field in new[] { "description", "placeholders" }.Where(left.Document.ContainsKey))
            {
                (left.Document[field], right.Document[field]) = (right.Document[field]?.DeepClone(), left.Document[field]?.DeepClone());
            }

            lines[left.At] = left.Document.ToJsonString();
            lines[right.At] = right.Document.ToJsonString();
        });

        var swap = (Folder: swapFolder, Counts: await Of(swapFolder));

        Report(swap.Counts.Total == plain.Counts.Total, $"exchanging {broken} and {sound} keeps the total: {plain.Counts.Total}, {swap.Counts.Total}");
        Expect($"{sound} losing its value at an equal total fails", Between(plain, swap), 1, $"\n  {sound}: 0 in");

        // Changes that hide a missing value.
        var hidden = plain.Counts.Pages.First(pair => pair.Value.Length > 0 && pair.Key.StartsWith("/effect/", StringComparison.Ordinal)).Key;
        var without = plain.Counts with { Pages = plain.Counts.Pages.Where(pair => pair.Key != hidden).ToDictionary() };

        Expect("another marker text fails", Between(plain, (plainFolder, plain.Counts with { Markers = ["unknown"] })), 1, "Restore \"[not in the build]\"");
        Expect("a page hidden in the codex fails", Between(plain, (plainFolder, without)), 1, $"\n  {hidden} has no page now");
        Expect("an entity dropped with its missing value fails", Between(plain, (plainFolder, without with { Entities = [.. without.Entities.Where(page => page != hidden)] })), 1, $"\n  {hidden} was dropped");

        // The codex prints another text for a missing value, and the export gains a missing value.
        var renderer = Path.Combine(tree, "src", "Fellowship.Codex", "Services", "RichTextService.cs");
        var original = File.ReadAllText(renderer);

        foreach (var words in new[] { "a lot", "" })
        {
            var reworded = original.Replace(": Substitution.Missing;", $": new Substitution(\"{words}\");", StringComparison.Ordinal);

            if (reworded == original) throw new CannotRun("RichTextService.cs has no Substitution.Missing for the self-test to change.");

            File.WriteAllText(renderer, reworded);

            var after = (risesFolder, await Of(risesFolder));

            Report(after.Item2.Total < plain.Counts.Total, $"printing \"{words}\" lowers the printed count: {plain.Counts.Total}, {after.Item2.Total}");
            Expect($"printing \"{words}\" for a new missing value fails", Between(plain, after), 1, "text tokens with no value. It was given", "\nNEW TEXT (1)", "{SelfTest}");
        }

        File.WriteAllText(renderer, original);

        // The codex throws on one page.
        var razor = Path.Combine(tree, "src", "Fellowship.Codex", "Components", "Pages", "EntityPage.razor");
        var source = File.ReadAllText(razor);
        var throws = Regex.Replace(source, @"(protected override void OnParametersSet\(\)\s*\{)", "$1 if (Slug == \"effect\" && Id == 1869) throw new InvalidOperationException(\"self-test\");");

        if (throws == source) throw new CannotRun("EntityPage.razor has no OnParametersSet() for the self-test to change.");

        File.WriteAllText(razor, throws);
        Expect("a page that throws fails", Between(plain, (plainFolder, await Of(plainFolder))), 1, "\nCOULD NOT BE FETCHED (1 page", "\n  /effect/1869");

        Console.Out.WriteLine(missed == 0 ? "PASS: the self-test met every expectation." : $"FAIL: the self-test missed {missed} expectations.");

        return missed == 0 ? 0 : 1;
    }
    finally
    {
        Discard(folder);
    }
}

sealed record Counts(
    string Build,
    string[] Markers,
    Dictionary<string, string[]> Pages,
    Dictionary<string, string[]> Readings,
    Dictionary<string, bool> Tokens,
    Dictionary<string, bool> Texts,
    string[] Entities,
    Dictionary<string, string> Failed)
{
    public int Total => Pages.Values.Sum(lines => lines.Length);

    public int Missing => Texts.Count(text => !text.Value);
}

sealed record Baseline(string Name, Counts Counts, Func<string> Entities);

sealed record Loss(Baseline Side, List<string> Reasons, List<string> Lines);

sealed record Verdict(int Exit, string Text, IReadOnlyList<string> Lost);

sealed class CannotRun(string message) : Exception(message);

static class PageOrder
{
    public static Comparer<string> Comparer { get; } = Comparer<string>.Create((left, right) =>
    {
        var ((leftSlug, leftId), (rightSlug, rightId)) = (Parts(left), Parts(right));

        return string.CompareOrdinal(leftSlug, rightSlug) is var slugs and not 0 ? slugs
            : leftId.CompareTo(rightId) is var ids and not 0 ? ids
            : string.CompareOrdinal(left, right);
    });

    private static (string Slug, long Id) Parts(string page)
    {
        var parts = page.Split('/');

        return (parts.ElementAtOrDefault(1) ?? "", long.TryParse(parts.ElementAtOrDefault(2), out var id) ? id : -1);
    }
}
