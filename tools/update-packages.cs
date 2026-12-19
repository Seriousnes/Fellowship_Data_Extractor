// Sets every package version to the latest stable release compatible with the SDK pinned in global.json.
//
//   dotnet run tools/update-packages.cs [-- --dry-run]
//       --dry-run prints the updates and changes no file.
//
// The versions are in src/Directory.Packages.props and the #:package lines of tools/. A deprecated package is listed.
// A release is compatible when all of these hold:
//   - It supports the target framework of each project with a reference to it.
//   - A Microsoft.CodeAnalysis package is no newer than the compiler of the pinned SDK. An older compiler does not load a
//     source generator built against a newer one.
//   - It is inside the range each other package declares for it. A maximum the present versions already exceed is
//     a deliberate override, and stays one.
//   - Its major version is at most the MaxMajor attribute of its PackageVersion, where there is one.
// The lock files are regenerated after an update.
// Exit codes: 0 updated or already up to date, 1 no compatible set or a failed restore, 2 bad arguments or no pinned SDK.
#:package NuGet.Protocol@8.0.1
#:package System.Security.Cryptography.Pkcs@11.0.1
#:property TargetFramework=net10.0
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using NuGet.Common;
using NuGet.Frameworks;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;
using NuGet.Versioning;

const string Feed = "https://api.nuget.org/v3/index.json";
const string Solution = "src/FellowshipExtractor.slnx";
const string CompilerPackages = "Microsoft.CodeAnalysis";

if (args.Any(arg => arg != "--dry-run"))
{
    Console.Error.WriteLine("Usage: dotnet run tools/update-packages.cs [-- --dry-run]");
    return 2;
}

var dryRun = args.Length > 0;
var root = Directory.GetCurrentDirectory();

while (!File.Exists(Path.Combine(root, "global.json")))
{
    if (Path.GetDirectoryName(root) is not { } parent)
    {
        Console.Error.WriteLine("No global.json is in the current directory or a folder above it.");
        return 2;
    }

    root = parent;
}

using var globalJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "global.json")));
var pinned = NuGetVersion.Parse(globalJson.RootElement.GetProperty("sdk").GetProperty("version").GetString()!);

// SDKs of one feature band have the same compiler.
var sdk = Run("dotnet", "--list-sdks").Output
    .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Select(line => Regex.Match(line, @"^(\S+) \[(.+)\]$"))
    .Where(match => match.Success)
    .Select(match => (Version: NuGetVersion.Parse(match.Groups[1].Value), Folder: match.Groups[2].Value))
    .Where(each => each.Version >= pinned && each.Version.Major == pinned.Major && each.Version.Minor == pinned.Minor
        && each.Version.Patch / 100 == pinned.Patch / 100)
    .OrderBy(each => each.Version)
    .FirstOrDefault();

if (sdk.Version is null)
{
    Console.Error.WriteLine($"No SDK of the {pinned} feature band is installed. The compiler's version is read from it.");
    return 2;
}

var compilerFile = Path.Combine(sdk.Folder, sdk.Version.ToString(), "Roslyn", "bincore", "Microsoft.CodeAnalysis.dll");
var compiler = new NuGetVersion(AssemblyName.GetAssemblyName(compilerFile).Version!);
Console.WriteLine($"SDK {pinned}, compiler {compiler.ToNormalizedString()}");

var propsFile = Path.Combine(root, "src", "Directory.Packages.props");
var projectFiles = Directory.GetDirectories(Path.Combine(root, "src")).SelectMany(folder => Directory.GetFiles(folder, "*.csproj")).ToList();
var toolFiles = Directory.GetFiles(Path.Combine(root, "tools"), "*.cs");
var packages = new Dictionary<string, Package>(StringComparer.OrdinalIgnoreCase);

// Each pattern has the text before the version, the package id and the version.
var places = new List<(string File, Regex Pattern)>
{
    (propsFile, new Regex("""(?<before><PackageVersion\s+Include="(?<id>[^"]+)"\s+Version=")(?<version>[^"]+)""")),
};
places.AddRange(toolFiles.Select(file => (file, new Regex("""(?<before>^#:package (?<id>[^@\s]+)@)(?<version>\S+)""", RegexOptions.Multiline))));

foreach (var (file, pattern) in places)
{
    foreach (Match match in pattern.Matches(File.ReadAllText(file)))
    {
        var id = match.Groups["id"].Value;
        var version = NuGetVersion.Parse(match.Groups["version"].Value);

        if (!packages.TryGetValue(id, out var package)) packages[id] = package = new Package(id, version);
        else if (version < package.Current) package.Current = version;
    }
}

foreach (var element in XDocument.Load(propsFile).Descendants("PackageVersion"))
{
    if (element.Attribute("MaxMajor") is { } most) packages[element.Attribute("Include")!.Value].MaxMajor = int.Parse(most.Value);
}

foreach (var file in projectFiles)
{
    var project = XDocument.Load(file);
    var framework = NuGetFramework.Parse(project.Descendants("TargetFramework").Single().Value);
    var references = project.Descendants("PackageReference").Select(each => each.Attribute("Include")!.Value);

    foreach (var id in references) packages[id].Frameworks.Add(framework);
}

foreach (var file in toolFiles)
{
    var text = File.ReadAllText(file);
    var framework = Regex.Match(text, @"^#:property TargetFramework=(\S+)", RegexOptions.Multiline);

    foreach (Match match in Regex.Matches(text, @"^#:package ([^@\s]+)@", RegexOptions.Multiline))
    {
        packages[match.Groups[1].Value].Frameworks.Add(
            NuGetFramework.Parse(framework.Success ? framework.Groups[1].Value : $"net{pinned.Major}.{pinned.Minor}"));
    }
}

var repository = Repository.Factory.GetCoreV3(Feed);
var metadata = await repository.GetResourceAsync<PackageMetadataResource>()
    ?? throw new InvalidOperationException($"{Feed} has no package metadata.");
using var cache = new SourceCacheContext { NoCache = true };

await Parallel.ForEachAsync(packages.Values, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (package, cancel) =>
{
    var releases = await metadata.GetMetadataAsync(package.Id, includePrerelease: false, includeUnlisted: false, cache, NullLogger.Instance, cancel);

    package.Releases = releases
        .Select(each => new Release(each.Identity.Version, [.. each.DependencySets], each))
        .Where(each => each.Version >= package.Current)
        .OrderByDescending(each => each.Version)
        .ToList();
});

foreach (var package in packages.Values)
{
    package.Present = package.Releases.Find(each => each.Version == package.Current);
    package.Newest = package.Releases.FirstOrDefault()?.Version ?? package.Current;
    package.Releases.RemoveAll(release => Refusal(package, release) is not null);

    if (package.Releases.Count == 0)
    {
        Console.Error.WriteLine($"{package.Id} has no listed release compatible with SDK {pinned} at {package.Current} or above.");
        return 1;
    }
}

// Each pass removes the newest release of one package of a pair outside the declared range, so the loop ends.
for (var settled = false; !settled;)
{
    settled = true;

    foreach (var package in packages.Values)
    {
        foreach (var (id, range) in Dependencies(package, package.Releases[0]))
        {
            if (!packages.TryGetValue(id, out var dependency) || Allows(package, dependency, range, dependency.Releases[0].Version)) continue;

            settled = false;

            var lower = dependency.Releases.FindIndex(each => Allows(package, dependency, range, each.Version));
            var lowered = lower > 0 ? dependency : package;

            lowered.Reason = lower > 0
                ? $"{package.Id} {package.Releases[0].Version} needs {range.PrettyPrint()}"
                : $"{package.Releases[0].Version} needs {id} {range.PrettyPrint()}";
            lowered.Releases.RemoveRange(0, lower > 0 ? lower : 1);

            if (lowered.Releases.Count == 0)
            {
                Console.Error.WriteLine($"{lowered.Id} has no compatible release: {lowered.Reason}.");
                return 1;
            }

            break;
        }
    }
}

foreach (var package in packages.Values.OrderBy(each => each.Id, StringComparer.OrdinalIgnoreCase))
{
    var chosen = package.Releases[0].Version;

    if (chosen != package.Current) Console.WriteLine($"  {package.Id} {package.Current} -> {chosen}");
    if (chosen != package.Newest) Console.WriteLine($"  {package.Id} stays below {package.Newest}: {package.Reason}");
    if (await package.Releases[0].Metadata.GetDeprecationMetadataAsync() is { } deprecation)
    {
        var alternative = deprecation.AlternatePackage is { } other ? $", use {other.PackageId}" : "";
        Console.WriteLine($"  {package.Id} is deprecated ({string.Join(", ", deprecation.Reasons)}){alternative}");
    }
}

var changed = 0;

foreach (var (file, pattern) in places)
{
    var text = File.ReadAllText(file);
    var updated = pattern.Replace(text, match => match.Groups["before"].Value + packages[match.Groups["id"].Value].Releases[0].Version);

    if (updated == text) continue;

    changed++;
    if (!dryRun) File.WriteAllText(file, updated);
}

Console.WriteLine(changed == 0 ? "Every package is up to date." : $"{changed} file(s) {(dryRun ? "to change" : "changed")}.");

if (dryRun || changed == 0) return 0;

var restore = Run("dotnet", "restore", Solution, "--force-evaluate");
if (restore.ExitCode != 0) Console.Error.WriteLine(restore.Output);

return restore.ExitCode == 0 ? 0 : 1;

string? Refusal(Package package, Release release)
{
    string? reason = null;

    if (package.MaxMajor is { } most && release.Version.Major > most)
        reason = $"MaxMajor is {most}";
    else if (package.Id.StartsWith(CompilerPackages, StringComparison.OrdinalIgnoreCase) && release.Version > compiler)
        reason = $"the compiler is {compiler.ToNormalizedString()}";
    else if (release.Sets.Count > 0 && package.Frameworks.FirstOrDefault(each => release.Sets.GetNearest(each) is null) is { } framework)
        reason = $"no support for {framework.GetShortFolderName()}";

    if (reason is not null) package.Reason ??= reason;

    return reason;
}

static IEnumerable<(string Id, VersionRange Range)> Dependencies(Package package, Release release) =>
    package.Frameworks
        .SelectMany(framework => release.Sets.GetNearest(framework)?.Packages ?? [])
        .Select(each => (each.Id, each.VersionRange))
        .Distinct();

static bool Allows(Package package, Package dependency, VersionRange range, NuGetVersion version)
{
    if (range.Satisfies(version)) return true;
    if (range.HasLowerBound && version < range.MinVersion!) return false;

    return package.Present is { } present
        && Dependencies(package, present).Any(each =>
            each.Id.Equals(dependency.Id, StringComparison.OrdinalIgnoreCase)
            && each.Range.HasUpperBound
            && dependency.Current >= each.Range.MaxVersion!
            && !each.Range.Satisfies(dependency.Current));
}

(int ExitCode, string Output) Run(string command, params string[] arguments)
{
    var start = new ProcessStartInfo(command, arguments) { RedirectStandardOutput = true, WorkingDirectory = root };

    using var process = Process.Start(start)!;
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();

    return (process.ExitCode, output);
}

sealed class Package(string id, NuGetVersion current)
{
    public string Id { get; } = id;
    public NuGetVersion Current { get; set; } = current;
    public NuGetVersion Newest { get; set; } = current;
    public int? MaxMajor { get; set; }
    public HashSet<NuGetFramework> Frameworks { get; } = [];
    public List<Release> Releases { get; set; } = [];
    public Release? Present { get; set; }
    public string? Reason { get; set; }
}

sealed record Release(NuGetVersion Version, List<NuGet.Packaging.PackageDependencyGroup> Sets, IPackageSearchMetadata Metadata);
