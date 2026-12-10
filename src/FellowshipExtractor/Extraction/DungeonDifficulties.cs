using CUE4Parse.FileProvider;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Objects;

namespace FellowshipExtractor.Extraction;

public sealed record EternalDungeonRow(string Key, int Difficulty, IReadOnlyList<string> ActiveModifiers);

public sealed class DungeonDifficulties
{
    public const string RowStructure = "/Script/fellowship.CREternalDungeonTableRow";

    public const string DifficultyField = "Difficulty";
    public const string LevelField = "LevelID";
    public const string ModifiersField = "ActiveModifiers";

    private readonly Dictionary<string, List<EternalDungeonRow>> _byLevel = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _byLevel.Count;

    public int RowCount => _byLevel.Values.Sum(rows => rows.Count);

    public DungeonDifficulties(AbstractFileProvider provider, IReadOnlyList<FAssetData> assets, IReadOnlySet<int> listed)
    {
        foreach (var objectPath in TableFinder.ByRowStructure(assets, RowStructure))
        {
            if (!provider.TryLoadPackageObject<UDataTable>(
                AbilityPresentationIndex.PackagePath(objectPath), out var table)) continue;

            foreach (var (rowName, row) in table.RowMap)
            {
                if (PropertyWalk.AsOrdinal(PropertyWalk.Get(row, DifficultyField)?.GenericValue) is not { } difficulty) continue;
                if (!listed.Contains(difficulty)) continue;
                if (PropertyWalk.GetString(row, LevelField) is not { Length: > 0 } level) continue;

                if (!_byLevel.TryGetValue(level, out var rows)) _byLevel[level] = rows = [];

                rows.Add(new EternalDungeonRow(rowName.Text, difficulty, Modifiers(row)));
            }
        }

        if (_byLevel.Count == 0)
        {
            throw new InvalidOperationException(
                $"No table of {RowStructure} rows names a level at a difficulty the Eternal league lists, so no " +
                "dungeon would state the difficulties it runs at.");
        }

        foreach (var rows in _byLevel.Values)
        {
            rows.Sort((left, right) => left.Difficulty != right.Difficulty
                ? left.Difficulty.CompareTo(right.Difficulty)
                : string.CompareOrdinal(left.Key, right.Key));
        }
    }

    public IReadOnlyList<int>? For(string levelTag) =>
        _byLevel.TryGetValue(levelTag, out var rows) ? [.. rows.Select(row => row.Difficulty).Distinct()] : null;

    public IReadOnlyList<EternalDungeonRow> Rows(string levelTag) =>
        _byLevel.TryGetValue(levelTag, out var rows) ? rows : [];

    private static IReadOnlyList<string> Modifiers(IPropertyHolder row) =>
        PropertyWalk.Get(row, ModifiersField)?.GenericValue is UScriptArray listed
            ? [.. listed.Properties.Select(entry => PropertyWalk.AsString(entry?.GenericValue)).OfType<string>()]
            : [];
}
