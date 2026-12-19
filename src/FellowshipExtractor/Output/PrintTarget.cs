using System.Text.Json;

using Fellowship.SDK.Documents;

namespace FellowshipExtractor.Output;

/// <summary>
/// Target for a run with no file written. Each document of a named type and id is one line of
/// <paramref name="output" />, the line the export has for it. With no key named, every document is.
/// </summary>
public sealed class PrintTarget(IReadOnlySet<DocumentKey> keys, TextWriter output) : IExportTarget
{
    private readonly HashSet<DocumentKey> _printed = [];

    /// <summary>Named keys with no document in the run.</summary>
    public IReadOnlyList<DocumentKey> Absent => [.. keys.Except(_printed)];

    public async Task WriteDocumentAsync(EntityDocument document, CancellationToken cancellationToken)
    {
        var key = new DocumentKey(EntityTypes.Slug(EntityTypes.TypeOf(document)), document.Id);

        if (keys.Count > 0 && !keys.Contains(key)) return;

        _printed.Add(key);

        await output.WriteLineAsync(JsonSerializer.Serialize<EntityDocument>(document, EntityDocuments.Options));
    }

    public Task WriteSettingsAsync(SettingsFile settings, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task WriteImageAsync(string name, byte[] content, CancellationToken cancellationToken) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
