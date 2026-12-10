using System.Text.Json;
using System.Text.Json.Nodes;

using Fellowship.SDK.Documents;

namespace Fellowship.Codex.Services;

public sealed record VersionValue(string Build, JsonNode? Value);

public interface IExportHistoryService
{
    IReadOnlyList<string> Builds { get; }

    IReadOnlyList<VersionValue> Of(EntityDocument document);

    EntityDocument? At(string build, EntityDocument document);

    IReadOnlyList<EntityDocument> At(string build, DocumentKey key);
}

public sealed class ExportHistoryService : IExportHistoryService
{
    private readonly ExportHistory history;

    public IReadOnlyList<string> Builds { get; }

    public ExportHistoryService(ExportHistory history)
    {
        this.history = history;

        Builds =
        [
            history.Latest,
            .. history.Older.Keys
                .OrderByDescending(ExportFolders.Number)
                .ThenByDescending(build => build, StringComparer.Ordinal),
        ];
    }

    public IReadOnlyList<VersionValue> Of(EntityDocument document)
    {
        var live = JsonSerializer.SerializeToNode(document, EntityDocuments.Options);
        var key = new DocumentKey(EntityTypes.Slug(EntityTypes.TypeOf(document)), document.Id);

        var readings = new List<VersionValue>(Builds.Count) { new(history.Latest, live) };

        foreach (var build in Builds.Skip(1))
        {
            readings.Add(new VersionValue(build, Matching(history.Older[build], key, live)));
        }

        return readings;
    }

    public EntityDocument? At(string build, EntityDocument document)
    {
        if (build == history.Latest) return document;

        if (!history.Older.TryGetValue(build, out var version)) return null;

        var live = JsonSerializer.SerializeToNode(document, EntityDocuments.Options);
        var key = new DocumentKey(EntityTypes.Slug(EntityTypes.TypeOf(document)), document.Id);

        return Read(Matching(version, key, live));
    }

    public IReadOnlyList<EntityDocument> At(string build, DocumentKey key)
    {
        if (build == history.Latest)
        {
            return EntityTypes.TryParse(key.Slug, out var type)
                ? [.. history.Snapshot.Entities.Where(document => document.Id == key.Id && EntityTypes.TypeOf(document) == type)]
                : [];
        }

        return history.Older.TryGetValue(build, out var version) && version.Documents.TryGetValue(key, out var lines)
            ? [.. lines.Select(line => Read(JsonNode.Parse(line.Span))).OfType<EntityDocument>()]
            : [];
    }

    private static EntityDocument? Read(JsonNode? document)
    {
        try
        {
            return document?.Deserialize<EntityDocument>(EntityDocuments.Options);
        }
        catch (Exception failure) when (failure is JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private static JsonNode? Matching(ExportVersion version, DocumentKey key, JsonNode? live)
    {
        if (!version.Documents.TryGetValue(key, out var lines) || lines.Count == 0) return null;

        if (lines.Count == 1) return JsonNode.Parse(lines[0].Span);

        foreach (var line in lines)
        {
            var reading = JsonNode.Parse(line.Span);

            if (DocumentVariants.Same(reading, live)) return reading;
        }

        return null;
    }
}
