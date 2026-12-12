using System.Collections.Concurrent;

using Fellowship.Codex.Models;
using Fellowship.SDK.Documents;

namespace Fellowship.Codex.Services;

public sealed record BuildNotes(string Build, string Previous, IReadOnlyList<PatchNote> Notes)
{
    private readonly HashSet<DocumentKey> noted = [.. Notes.Select(note => note.Key)];

    public bool Has(DocumentKey key) => noted.Contains(key);
}

public interface IPatchNotesService
{
    IReadOnlyList<string> Builds { get; }

    BuildNotes? Of(string build);

    DateTimeOffset? Date(string build);

    /// <summary>The build's project version from <see cref="BuildVersions" />, then its build id; the build id alone where it has none.</summary>
    string Label(string build);
}

/// <summary>Each build's patch notes, read with the export, each text resolved against its own build's document.</summary>
public sealed class PatchNotesService : IPatchNotesService
{
    private static readonly char[] Written = ['{', '<', '\r', '\n'];

    private readonly ExportHistory history;

    private readonly IExportHistoryService builds;

    private readonly ICodexViewService ui;

    private readonly BuildVersions versions;

    private readonly IReadOnlyDictionary<string, BuildNotes> notes;

    private readonly ConcurrentDictionary<string, SettingsFile?> settings = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Builds { get; }

    public PatchNotesService(
        ExportHistory history, IExportHistoryService builds, ICodexViewService ui, BuildVersions versions)
    {
        this.history = history;
        this.builds = builds;
        this.ui = ui;
        this.versions = versions;

        var every = builds.Builds;

        Builds = [.. every.SkipLast(1)];

        notes = every.Zip(every.Skip(1))
            .Where(pair => history.Notes.ContainsKey(pair.First))
            .ToDictionary(
                pair => pair.First,
                pair => new BuildNotes(
                    pair.First,
                    pair.Second,
                    [.. history.Notes[pair.First].Select(note => Read(note, pair.First, pair.Second)).OfType<PatchNote>()]),
                StringComparer.Ordinal);
    }

    private PatchNote? Read(PatchNote note, string build, string previous)
    {
        if (!note.Fields.Any(Reads)) return note;

        var fields = new List<PatchNoteField>(note.Fields.Count);

        foreach (var field in note.Fields)
        {
            if (!Reads(field))
            {
                fields.Add(field);
                continue;
            }

            var older = Plain(field.Older, previous, note.Key);
            var newer = Plain(field.Newer, build, note.Key);

            if (older is not null && newer is not null && Words(older).SequenceEqual(Words(newer))) continue;

            fields.Add(new PatchNoteField(field.Label, older, newer));
        }

        return fields.Count == 0 && !note.Added ? null : note with { Fields = fields };
    }

    private static bool Reads(PatchNoteField field) =>
        field.Older?.IndexOfAny(Written) >= 0 || field.Newer?.IndexOfAny(Written) >= 0;

    private static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private string? Plain(string? text, string build, DocumentKey key)
    {
        text = text?.Replace("\r\n", "\n", StringComparison.Ordinal);

        if (text?.Contains('{') is not true) return ui.PlainText(text, null, null);

        var documents = builds.At(build, key);
        var document = documents.FirstOrDefault(named => 
                DocumentFields.Text(named, nameof(AbilityDocument.Description))?.Replace("\r\n", "\n", StringComparison.Ordinal) == text)
            ?? documents.FirstOrDefault();

        return document is null
            ? ui.PlainText(text, null, null)
            : ui.PlainText(text, CodexView.PlaceholdersOf(document), FellowshipCodex.Schools(document));
    }

    public BuildNotes? Of(string build) => notes.GetValueOrDefault(build);

    public DateTimeOffset? Date(string build) => Settings(build)?.BuildDate;

    public string Label(string build) =>
        versions.Of(build) is { Length: > 0 } version
            ? $"{version} ({build})"
            : build;

    private SettingsFile? Settings(string build) =>
        settings.GetOrAdd(build, named => named == history.Latest
            ? history.Snapshot.Settings
            : history.Older.TryGetValue(named, out var version) ? Stated(version.Settings) : null);

    private static SettingsFile? Stated(string settings)
    {
        try
        {
            return settings.Length > 0 ? ExportReader.ReadSettings(settings) : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
