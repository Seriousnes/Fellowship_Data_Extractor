using System.Text.Json.Nodes;

using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Objects;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class EternalDungeonTests
{
    private const string Table = "fellowship/Content/MatchMaking/DT_EternalDungeons.DT_EternalDungeons";
    private const string ConfigSection = "/Script/fellowship.CRFellowshipModifierSubsystem";
    private const string ConfigKey = "EternalDungeonDataTable";
    private const string DungeonAffixSlug = "dungeon-affix";

    private sealed record Row(string Key, int Difficulty, string Level, IReadOnlyList<string> Modifiers);

    private sealed record Listing(string Key, int Difficulty, IReadOnlyList<int> Modifiers);

    private static IReadOnlyList<Row> Rows() =>
    [
        .. Export.Provider.LoadPackageObject<UDataTable>(Table).RowMap.Select(entry => new Row(
            entry.Key.Text,
            PropertyWalk.AsOrdinal(PropertyWalk.Get(entry.Value, DungeonDifficulties.DifficultyField)?.GenericValue)!.Value,
            PropertyWalk.GetString(entry.Value, DungeonDifficulties.LevelField)!,
            [
                .. Assert.IsType<UScriptArray>(
                        PropertyWalk.Get(entry.Value, DungeonDifficulties.ModifiersField)?.GenericValue).Properties
                    .Select(modifier => PropertyWalk.AsString(modifier?.GenericValue)!),
            ])),
    ];

    private static IReadOnlyDictionary<string, int> Ids(string table) =>
        CsvTables.Current([.. CsvTables.ReadTags(Export.Provider)])
            .Where(tag => tag.Table == table)
            .ToDictionary(tag => tag.Name, tag => tag.NetId, StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyDictionary<int, JsonObject> Dungeons() =>
        Export.Loaded.Documents
            .Where(row => row.Type == EntityType.Dungeon)
            .ToDictionary(row => row.Id, row => row.Body);

    private static IReadOnlyList<Listing> Listings(JsonObject dungeon) =>
    [
        .. (dungeon["eternalDungeons"]?.AsArray() ?? []).Select(listing => new Listing(
            listing!["key"]!.GetValue<string>(),
            listing["difficulty"]!.GetValue<int>(),
            [.. (listing["activeModifiers"]?.AsArray() ?? []).Select(modifier => modifier!["id"]!.GetValue<int>())])),
    ];

    private static LeagueEntry Eternal =>
        Export.Loaded.Settings.Leagues.Single(league => league.Kind == LeagueKind.Eternal);

    [Fact]
    public void EveryRowIsAnEternalDungeonOfItsLevelsDocument()
    {
        var levels = Ids(TypeResolver.LevelTable);
        var modifiers = Ids(ModifierInfo.Table);
        var rows = Rows();

        Assert.NotEmpty(rows);

        var expected = rows
            .GroupBy(row => levels[row.Level])
            .ToDictionary(
                level => level.Key,
                level => level
                    .OrderBy(row => row.Difficulty)
                    .ThenBy(row => row.Key, StringComparer.Ordinal)
                    .Select(row => new Listing(row.Key, row.Difficulty, [.. row.Modifiers.Select(tag => modifiers[tag])]))
                    .ToArray());

        Assert.All(Dungeons(), dungeon =>
        {
            var listed = Listings(dungeon.Value);
            var rowsOfLevel = expected.GetValueOrDefault(dungeon.Key, []);

            Assert.Equal(rowsOfLevel.Select(row => (row.Key, row.Difficulty)), listed.Select(row => (row.Key, row.Difficulty)));
            Assert.All(rowsOfLevel.Zip(listed), pair => Assert.Equal(pair.First.Modifiers, pair.Second.Modifiers));
        });

        Assert.Equal(expected.Keys.Order(), Dungeons().Where(dungeon => dungeon.Value["eternalDungeons"] is not null).Select(dungeon => dungeon.Key).Order());
    }

    [Fact]
    public void ADungeonsDifficultiesAreTheDistinctDifficultiesOfItsRows()
    {
        var levels = Ids(TypeResolver.LevelTable);

        var expected = Rows()
            .GroupBy(row => levels[row.Level])
            .ToDictionary(level => level.Key, level => level.Select(row => row.Difficulty).Distinct().Order().ToArray());

        Assert.All(Dungeons(), dungeon => Assert.Equal(
            expected.GetValueOrDefault(dungeon.Key),
            dungeon.Value["difficulties"]?.AsArray().Select(step => step!.GetValue<int>()).ToArray()));
    }

    [Fact]
    public void EveryRowsDifficultyIsOneTheEternalLeagueLists()
    {
        var listed = Eternal.Difficulties.ToHashSet();

        Assert.All(Rows(), row => Assert.Contains(row.Difficulty, listed));
    }

    [Fact]
    public void EveryActiveModifierIsADungeonAffixDocument()
    {
        var affixes = Export.Loaded.Documents
            .Where(row => row.Type == EntityType.DungeonAffix)
            .ToDictionary(row => row.Id, row => row.Name);

        var references = Dungeons().Values
            .SelectMany(dungeon => dungeon["eternalDungeons"]?.AsArray() ?? [])
            .SelectMany(listing => listing!["activeModifiers"]?.AsArray() ?? [])
            .ToArray();

        Assert.NotEmpty(references);
        Assert.All(references, reference =>
        {
            Assert.Equal(DungeonAffixSlug, reference!["type"]!.GetValue<string>());

            var id = reference["id"]!.GetValue<int>();

            Assert.True(affixes.ContainsKey(id), $"No dungeon-affix document {id}.");
            Assert.Equal(affixes[id], reference["name"]?.GetValue<string>());
        });
    }

    [Fact]
    public void TheConfigNamesTheTableRead()
    {
        var named = ConfigIni.Read(Export.Provider, ItemSettings.ConfigPath, ConfigSection).Text(ConfigKey).Trim('"');

        var read = TableFinder.ByRowStructure(
            [.. AssetRegistry.ReadAssets(Export.Provider)], DungeonDifficulties.RowStructure);

        Assert.Equal([named], read, StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(21, "UM.9_A", 9, "Beguiler's Presence")]
    [InlineData(21, "UM.9_B", 9, "Greater Warpstones")]
    [InlineData(7, "C-FK.10", 10, "Meteor Rain")]
    public void AListingHasItsModifiers(int dungeon, string key, int difficulty, string modifier)
    {
        var listing = Assert.Single(
            Dungeons()[dungeon]["eternalDungeons"]!.AsArray(),
            listing => listing!["key"]!.GetValue<string>() == key)!;

        Assert.Equal(difficulty, listing["difficulty"]!.GetValue<int>());
        Assert.Equal(
            [modifier],
            listing["activeModifiers"]!.AsArray().Select(reference => reference!["name"]!.GetValue<string>()));
    }
}
