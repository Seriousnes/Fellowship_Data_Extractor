using Fellowship.SDK.Documents;

namespace Fellowship.Codex.Services;

/// <summary>Each build's project version, read from <see cref="BuildVersionsFile.FileName" /> beside the binary.</summary>
public sealed class BuildVersions
{
    private readonly Dictionary<string, BuildVersion> byBuild;

    public BuildVersions(IEnumerable<BuildVersion> versions) =>
        byBuild = versions.ToDictionary(version => version.Build, StringComparer.Ordinal);

    public static BuildVersions Load() =>
        new(BuildVersionsFile.Read(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, BuildVersionsFile.FileName))));

    public IReadOnlyCollection<BuildVersion> All => byBuild.Values;

    public string? Of(string build) => byBuild.GetValueOrDefault(build)?.ProjectVersion;
}
