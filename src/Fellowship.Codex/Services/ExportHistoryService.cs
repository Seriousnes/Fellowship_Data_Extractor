using System.Text.Json;
using System.Text.Json.Nodes;

using Fellowship.SDK.Documents;

using Fellowship.Codex.Models;

namespace Fellowship.Codex.Services;

public sealed record VersionValue(string Build, JsonNode? Value);

/// <summary>An entity absent from the current build, read from <see cref="Build" />, the newest build holding it.</summary>
public sealed record Removal(string Build, string RemovedIn, IReadOnlyList<EntityDocument> Readings);

public interface IExportHistoryService
{
    IReadOnlyList<string> Builds { get; }

    IReadOnlyList<Removal> Removals { get; }

    Removal? Removed(EntityType type, int id);

    IReadOnlyList<string> FormerNames(EntityDocument document);

    IReadOnlyList<VersionValue> Of(EntityDocument document);

    EntityDocument? At(string build, EntityDocument document);

    IReadOnlyList<EntityDocument> At(string build, DocumentKey key);
}

public sealed class ExportHistoryService : IExportHistoryService
{
    private readonly ExportHistory history;

    private readonly Dictionary<DocumentKey, Removal> removed = [];

    private readonly Dictionary<DocumentKey, List<string>> names = [];

    public IReadOnlyList<string> Builds { get; }

    public IReadOnlyList<Removal> Removals { get; }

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

        var seen = new HashSet<DocumentKey>(history.Snapshot.Entities.Select(Key));

        for (var at = 1; at < Builds.Count; at++)
        {
            foreach (var (key, lines) in history.Older[Builds[at]].Documents)
            {
                if (!seen.Add(key)) continue;
                if (!EntityTypes.TryParse(key.Slug, out var type) || !PublicTypes.IsListed(type)) continue;

                EntityDocument[] readings = [.. lines.Select(line => Read(JsonNode.Parse(line.Span))).OfType<EntityDocument>()];

                if (readings.Length > 0) removed[key] = new Removal(Builds[at], Builds[at - 1], readings);
            }
        }

        Removals = [.. removed.Values];

        foreach (var note in history.Notes.Values.SelectMany(notes => notes))
        {
            foreach (var field in note.Fields)
            {
                if (field.Label != nameof(EntityDocument.Name)) continue;

                if (!names.TryGetValue(note.Key, out var list)) names[note.Key] = list = [];

                foreach (var name in (string?[])[field.Older, field.Newer])
                {
                    if (name is { Length: > 0 } && !list.Contains(name, StringComparer.OrdinalIgnoreCase)) list.Add(name);
                }
            }
        }
    }

    private static DocumentKey Key(EntityDocument document) =>
        new(EntityTypes.Slug(EntityTypes.TypeOf(document)), document.Id);

    private bool Gone(DocumentKey key, EntityDocument document) =>
        removed.TryGetValue(key, out var removal) && removal.Readings.Contains(document);

    public Removal? Removed(EntityType type, int id) =>
        removed.GetValueOrDefault(new DocumentKey(EntityTypes.Slug(type), id));

    public IReadOnlyList<string> FormerNames(EntityDocument document) =>
        names.TryGetValue(Key(document), out var list)
            ? [.. list.Where(name => !string.Equals(name, document.Name, StringComparison.OrdinalIgnoreCase))]
            : [];

    public IReadOnlyList<VersionValue> Of(EntityDocument document)
    {
        var live = JsonSerializer.SerializeToNode(document, EntityDocuments.Options);
        var key = Key(document);

        var readings = new List<VersionValue>(Builds.Count) { new(history.Latest, Gone(key, document) ? null : live) };

        foreach (var build in Builds.Skip(1))
        {
            readings.Add(new VersionValue(build, Matching(history.Older[build], key, live)));
        }

        return readings;
    }

    public EntityDocument? At(string build, EntityDocument document)
    {
        var key = Key(document);

        if (build == history.Latest) return Gone(key, document) ? null : document;

        if (!history.Older.TryGetValue(build, out var version)) return null;

        var live = JsonSerializer.SerializeToNode(document, EntityDocuments.Options);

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
