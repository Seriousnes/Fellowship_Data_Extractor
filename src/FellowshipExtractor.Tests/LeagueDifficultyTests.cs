using System.Text.Json.Nodes;

using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Objects;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class LeagueDifficultyTests
{
    private const string LeagueTable = "fellowship/Content/MatchMaking/DT_GameFinderLeagues.DT_GameFinderLeagues";
    private const string EternalTable = "fellowship/Content/MatchMaking/DT_EternalDungeons.DT_EternalDungeons";
    private const string BucketDifficultyField = "Difficulty";
    private const string PinnacleBuckets = "PinnacleBuckets";
    private const string DungeonLevelType = "Dungeon";
    private const string AdventureLevelType = "Adventure";

    private static readonly string[] BucketFields = ["RankedBuckets", "EternalBuckets", PinnacleBuckets];

    private static IReadOnlyList<LeagueEntry> Leagues => Export.Loaded.Settings.Leagues;

    private static IReadOnlyList<(int Id, JsonObject Body)> Dungeons =>
        [.. Export.Loaded.Documents.Where(row => row.Type == EntityType.Dungeon).Select(row => (row.Id, row.Body))];

    private static IReadOnlyList<(int Id, Dungeon Level)> Levels()
    {
        var ids = CsvTables.Current([.. CsvTables.ReadTags(Export.Provider)])
            .Where(tag => tag.Table == TypeResolver.LevelTable)
            .ToDictionary(tag => tag.Name, tag => tag.NetId, StringComparer.OrdinalIgnoreCase);

        return
        [
            .. new DungeonNames(Export.Provider, [.. AssetRegistry.ReadAssets(Export.Provider)]).All
                .Where(level => ids.ContainsKey(level.Tag))
                .Select(level => (ids[level.Tag], level)),
        ];
    }

    private static IReadOnlySet<string> EternalLevels() =>
        Export.Provider.LoadPackageObject<UDataTable>(EternalTable).RowMap.Values
            .Select(row => PropertyWalk.GetString(row, DungeonDifficulties.LevelField)!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyList<int> Steps(IPropertyHolder league, IEnumerable<string> fields) =>
    [
        .. fields
            .Select(field => PropertyWalk.Get(league, field)?.GenericValue)
            .OfType<UScriptArray>()
            .SelectMany(buckets => buckets.Properties)
            .Select(bucket => bucket?.GenericValue)
            .OfType<FScriptStruct>()
            .Select(bucket => bucket.StructType)
            .OfType<IPropertyHolder>()
            .Select(bucket => PropertyWalk.AsOrdinal(PropertyWalk.Get(bucket, BucketDifficultyField)?.GenericValue) ?? 0),
    ];

    private static IReadOnlyDictionary<int, int[]> Reached(LeagueEntry league) =>
        Dungeons
            .Select(dungeon => (
                dungeon.Id,
                Entry: (dungeon.Body["leagueDifficulties"]?.AsArray() ?? [])
                    .SingleOrDefault(entry => entry!["leagueID"]!.GetValue<string>() == league.Tag)))
            .Where(dungeon => dungeon.Entry is not null)
            .ToDictionary(
                dungeon => dungeon.Id,
                dungeon => dungeon.Entry!["difficulties"]!.AsArray().Select(step => step!.GetValue<int>()).ToArray());

    [Fact]
    public void TheCreatureLadderIsTheDifficultiesTheLeaguesList()
    {
        var listed = Leagues.SelectMany(league => league.Difficulties).Distinct().Order();

        Assert.Equal(listed, Export.Loaded.Settings.DifficultyScaling.Keys.Order());
    }

    [Fact]
    public void ADungeonRunsOnlyAtADifficultyTheEternalLeagueLists()
    {
        var listed = Leagues
            .Where(league => league.Kind is LeagueKind.Eternal)
            .SelectMany(league => league.Difficulties)
            .ToHashSet();

        Assert.Contains(Dungeons, row => row.Body["difficulties"] is not null);
        Assert.All(Dungeons, row => Assert.All(
            row.Body["difficulties"]?.AsArray().Select(step => step!.GetValue<int>()) ?? [],
            difficulty => Assert.Contains(difficulty, listed)));
    }

    [Fact]
    public void TheDungeonsAvailableForCasualAreTheLevelInfoRowsWithTheFlag()
    {
        var flagged = Levels().Where(level => level.Level.AvailableForCasual is true).Select(level => level.Id).Order().ToArray();

        var casual = Dungeons
            .Where(row => row.Body["availableForCasual"]?.GetValue<bool>() is true)
            .Select(row => row.Id)
            .Order();

        Assert.NotEmpty(flagged);
        Assert.Equal(flagged, casual);
    }

    [Fact]
    public void ABucketDifficultyIsAStepIntoItsLeaguesDifficulties()
    {
        var leagues = new Leagues(Export.Provider, [.. AssetRegistry.ReadAssets(Export.Provider)]);
        var rows = Export.Provider.LoadPackageObject<UDataTable>(LeagueTable).RowMap
            .ToDictionary(entry => entry.Key.Text, entry => entry.Value);

        var stepped = leagues.All
            .Where(league => league.Kind is LeagueKind.Eternal or LeagueKind.Pinnacle)
            .ToArray();

        Assert.All(stepped, league =>
            Assert.Equal(Enumerable.Range(0, league.Difficulties.Count), Steps(rows[league.Row], BucketFields)));

        Assert.Equal(stepped.SelectMany(league => league.Difficulties).Distinct().Order(), leagues.Matched.Order());
        Assert.Equal(stepped.Min(league => league.MinimumDifficulty), leagues.Matched.Min());
    }

    [Fact]
    public void ALeaguesGameModeIsTheDungeonGameModeNamedForItsType()
    {
        var members = EnumOrdinals.Members(Export.Provider.MappingsContainer!.MappingsForGame!, Extraction.Leagues.DungeonGameModeEnum)
            .Values
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains(Leagues, league => league.GameMode is not null);
        Assert.All(Leagues, league =>
            Assert.Equal(members.Contains(league.Kind.ToString()) ? league.Kind.ToString() : null, league.GameMode));
    }

    [Fact]
    public void TheEternalLeagueReachesADungeonAtItsDifficulties()
    {
        var eternal = Leagues.Single(league => league.Kind == LeagueKind.Eternal);

        var expected = Dungeons
            .Where(dungeon => dungeon.Body["difficulties"] is not null)
            .ToDictionary(
                dungeon => dungeon.Id,
                dungeon => dungeon.Body["difficulties"]!.AsArray().Select(step => step!.GetValue<int>()).ToArray());

        var reached = Reached(eternal);

        Assert.NotEmpty(expected);
        Assert.Equal(expected.Keys.Order(), reached.Keys.Order());
        Assert.All(expected, dungeon => Assert.Equal(dungeon.Value, reached[dungeon.Key]));
    }

    [Fact]
    public void ThePinnacleLeagueReachesTheSeasonalPinnacleDungeon()
    {
        var rows = Export.Provider.LoadPackageObject<UDataTable>(LeagueTable).RowMap
            .ToDictionary(entry => entry.Key.Text, entry => entry.Value);

        var flagged = Levels()
            .Where(level => level.Level is { SeasonalPinnacle: true, EnabledInGame: true })
            .Select(level => level.Id)
            .Order()
            .ToArray();

        var pinnacle = Leagues.Where(league => league.Kind == LeagueKind.Pinnacle).ToArray();

        Assert.NotEmpty(flagged);
        Assert.NotEmpty(pinnacle);
        Assert.All(pinnacle, league =>
        {
            var bucketed = Steps(rows[league.Row], [PinnacleBuckets]).Select(step => league.Difficulties[step]).Distinct().ToArray();
            var reached = Reached(league);

            Assert.Equal(flagged, reached.Keys.Order());
            Assert.All(reached.Values, difficulties => Assert.Equal(bucketed, difficulties));
        });
    }

    [Fact]
    public void ACasualLeagueReachesTheLevelsAvailableForCasual()
    {
        var flagged = Levels()
            .Where(level => level.Level is { AvailableForCasual: true, EnabledInGame: true })
            .Select(level => level.Id)
            .Order()
            .ToArray();

        var casual = Leagues.Where(league => league.Kind == LeagueKind.Casual).ToArray();

        Assert.NotEmpty(flagged);
        Assert.NotEmpty(casual);
        Assert.All(casual, league =>
        {
            var reached = Reached(league);

            Assert.Equal(flagged, reached.Keys.Order());
            Assert.All(reached.Values, difficulties => Assert.Equal(league.Difficulties, difficulties));
        });
    }

    [Fact]
    public void ADungeonOrAdventureNoLeagueReachesIsNotEnabledInGame()
    {
        var eternal = EternalLevels();

        var unreached = Levels()
            .Where(level => level.Level.LevelType is DungeonLevelType or AdventureLevelType)
            .Where(level => !level.Level.EnabledInGame ||
                            (!eternal.Contains(level.Level.Tag) &&
                             level.Level.AvailableForCasual is not true &&
                             level.Level.SeasonalPinnacle is not true))
            .Select(level => level.Id)
            .Order()
            .ToArray();

        var disabled = Dungeons
            .Where(dungeon => dungeon.Body["levelType"]?.GetValue<string>() is DungeonLevelType or AdventureLevelType)
            .Where(dungeon => dungeon.Body["enabledInGame"]?.GetValue<bool>() is false)
            .Select(dungeon => dungeon.Id)
            .Order();

        Assert.NotEmpty(unreached);
        Assert.Equal(unreached, disabled);
        Assert.All(
            Dungeons.Where(dungeon => unreached.Contains(dungeon.Id)),
            dungeon => Assert.Null(dungeon.Body["leagueDifficulties"]));
    }
}
