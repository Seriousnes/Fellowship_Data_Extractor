using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fellowship.SDK.Documents;

/// <summary>
/// A build's project version. The extractor writes the version the game's DefaultGame.ini states for an installed
/// build. A build exported before that has the version of its Steam announcement, with <see cref="Live" /> the time
/// Steam made the build public and <see cref="Announcement" /> the announcement's title.
/// </summary>
public sealed record BuildVersion(string Build, string ProjectVersion, DateTimeOffset? Live = null, string? Announcement = null);

/// <summary>
/// Every build's project version, one entry per line of <see cref="FileName" />, newest build first. This file is
/// the one place a version is stored.
/// </summary>
public static class BuildVersionsFile
{
    public const string FileName = "build-versions.json";

    private static readonly BuildVersionsJson Relaxed = new(new JsonSerializerOptions(BuildVersionsJson.Default.Options)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    public static IReadOnlyList<BuildVersion> Read(string text) =>
        JsonSerializer.Deserialize(text, BuildVersionsJson.Default.BuildVersionArray)
        ?? throw new InvalidOperationException($"{FileName} deserialised to nothing.");

    public static string Write(IEnumerable<BuildVersion> versions)
    {
        var ordered = versions
            .OrderByDescending(version => long.TryParse(version.Build, out var number) ? number : -1)
            .ThenByDescending(version => version.Build, StringComparer.Ordinal)
            .ToArray();

        var text = new StringBuilder("[\n");

        for (var at = 0; at < ordered.Length; at++)
        {
            text.Append("  ").Append(JsonSerializer.Serialize(ordered[at], Relaxed.BuildVersion));
            text.Append(at + 1 < ordered.Length ? ",\n" : "\n");
        }

        return text.Append("]\n").ToString();
    }

    /// <summary>The versions with <paramref name="build" /> at <paramref name="version" />. Its other fields stay.</summary>
    public static IReadOnlyList<BuildVersion> With(IReadOnlyList<BuildVersion> versions, string build, string version)
    {
        var kept = versions.Where(entry => entry.Build != build).ToList();
        var known = versions.FirstOrDefault(entry => entry.Build == build);

        kept.Add(known is null ? new BuildVersion(build, version) : known with { ProjectVersion = version });

        return kept;
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BuildVersion[]))]
internal sealed partial class BuildVersionsJson : JsonSerializerContext;
