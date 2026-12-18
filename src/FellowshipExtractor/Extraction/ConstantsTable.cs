using CUE4Parse.FileProvider;

namespace FellowshipExtractor.Extraction;

public sealed class ConstantsTable
{
    private readonly Dictionary<string, List<ConstantRecord>> _byKey;
    private readonly HashSet<string> _namespaces = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<ConstantRecord>> _directChildren = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _hidden = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<string>> _named = new(StringComparer.OrdinalIgnoreCase);

    public ConstantsTable(AbstractFileProvider provider)
    {
        _byKey = new Dictionary<string, List<ConstantRecord>>(StringComparer.OrdinalIgnoreCase);

        foreach (var record in CsvTables.ReadConstants(provider))
        {
            if (!_byKey.TryGetValue(record.Key, out var list)) _byKey[record.Key] = list = [];
            list.Add(record);

            var segments = record.Key.Split('.');
            for (var i = 1; i < segments.Length; i++)
            {
                _namespaces.Add(string.Join('.', segments[..i]));
            }

            if (segments.Length < 2) continue;

            var parent = string.Join('.', segments[..^1]);
            if (!_directChildren.TryGetValue(parent, out var children)) _directChildren[parent] = children = [];
            children.Add(record);
        }
    }

    public int Count => _byKey.Count;

    public IEnumerable<string> Keys => _byKey.Keys;

    public (ConstantRecord? Record, string[] Tables) Lookup(string? rowName)
    {
        if (rowName is null || !_byKey.TryGetValue(rowName, out var list)) return (null, []);
        return (list[0], [.. list.Select(r => r.Table)]);
    }

    /// <summary>The row in the first of its files <paramref name="scanned"/> accepts.</summary>
    public ConstantRecord? In(string rowName, Func<string, bool> scanned) =>
        _byKey.TryGetValue(rowName, out var list) && list.FindIndex(record => scanned(record.File)) is >= 0 and var at
            ? list[at]
            : null;

    public bool IsNamespace(string prefix) => _namespaces.Contains(prefix);

    /// <summary>Every namespace whose last segment is the name and whose segment before it is the given one.</summary>
    public IReadOnlyList<string> NamespacesNamed(string parent, string name)
    {
        var suffix = $".{parent}.{name}";

        if (_named.TryGetValue(suffix, out var named)) return named;

        return _named[suffix] =
        [
            .. _namespaces.Where(scope => scope.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>Leaves the rows out of every namespace. <see cref="Lookup"/> has them still.</summary>
    public void Hide(IEnumerable<string> rows) => _hidden.UnionWith(rows);

    public int Hidden => _hidden.Count;

    public IReadOnlyList<ConstantRecord> DirectlyUnder(string prefix) =>
        _directChildren.TryGetValue(prefix, out var children)
            ? [.. children.Where(record => !_hidden.Contains(record.Key))]
            : [];

    public IEnumerable<ConstantRecord> AllUnder(string prefix)
    {
        var scope = prefix + '.';
        foreach (var (key, records) in _byKey)
        {
            if (key.StartsWith(scope, StringComparison.OrdinalIgnoreCase) && !_hidden.Contains(key)) yield return records[0];
        }
    }
}
