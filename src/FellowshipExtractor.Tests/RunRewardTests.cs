using CUE4Parse.UE4.Assets.Exports;

using Fellowship.SDK;
using Fellowship.SDK.Models;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class RunRewardTests
{
    private static SettingsFile Settings => Export.Loaded.Settings;

    private static RunRewardEntry Entry(LeagueKind kind) => Settings.RunRewards.Single(entry => entry.Kind == kind);

    private static double At(Curve? curve, double difficulty)
    {
        Assert.NotNull(curve);
        Assert.Equal("RCIM_Linear", curve.Interpolation);

        return CurveRows.Evaluate([.. curve.Points.Select(point => new CurveKey(point.Time, point.Value))], difficulty);
    }

    [Fact]
    public void EveryLeagueHasOneRunRewardTable()
    {
        var rewarded = Settings.RunRewards.SelectMany(entry => entry.Leagues).ToArray();

        Assert.NotEmpty(rewarded);
        Assert.Equal(
            Settings.Leagues.Select(league => (league.Tag, league.Name)).Order(),
            rewarded.Select(league => (league.Tag, league.Name)).Order());
    }

    [Fact]
    public void ALeagueOutsideCasualReadsItsTableAtItsOwnDifficulties()
    {
        foreach (var league in Settings.RunRewards.Where(entry => entry.Kind != LeagueKind.Casual).SelectMany(entry => entry.Leagues))
        {
            Assert.Equal(Settings.Leagues.Single(entry => entry.Tag == league.Tag).Difficulties, league.Difficulties);
        }
    }

    [Fact]
    public void TheCasualLeaguesReadTheirTableAtOneToThree()
    {
        Assert.Equal(
            [("Beginner", 1), ("Experienced", 2), ("Hardcore", 3)],
            Entry(LeagueKind.Casual).Leagues.Select(league => (league.Name, Assert.Single(league.Difficulties))));
    }

    [Fact]
    public void EternalSevenDropsRegalAt315AndLegendaryAt360()
    {
        var eternal = Entry(LeagueKind.Eternal);

        Assert.Equal(315, At(eternal.ItemLevel?.Low, 7));
        Assert.Equal(315, At(eternal.ItemLevel?.High, 7));
        Assert.Equal(360, At(eternal.ItemLevel?.Legendary, 7));
        Assert.Equal(97, At(eternal.RarityWeights?["Heroic"], 7));
        Assert.Equal(3, At(eternal.RarityWeights?["Legendary"], 7));
        Assert.Equal(4, At(eternal.ExtraGearRolls, 50));
    }

    [Theory]
    [InlineData(14, 5, 1)]
    [InlineData(19, 7.5, 2)]
    [InlineData(27, 10, 3)]
    public void APinnacleDifficultyHasItsLegendaryWeightAndExtraRolls(int difficulty, double legendary, double rolls)
    {
        var pinnacle = Entry(LeagueKind.Pinnacle);

        Assert.Equal(legendary, At(pinnacle.RarityWeights?["Legendary"], difficulty));
        Assert.Equal(rolls, At(pinnacle.ExtraGearRolls, difficulty));
    }

    [Fact]
    public void CasualHasItsCapsAndNoCurveItsTableHasNoRowFor()
    {
        var casual = Entry(LeagueKind.Casual);

        Assert.Equal([300d, 300d, 315d], new[] { 1, 2, 3 }.Select(tier => At(casual.ItemLevelCap, tier)));
        Assert.NotNull(casual.ItemLevelIncrease?.Low);
        Assert.NotNull(casual.ItemLevelIncrease?.High);
        Assert.Null(casual.ItemLevel);
        Assert.Null(casual.RarityWeights);
        Assert.Null(casual.ExtraGearRolls);
    }

    [Fact]
    public void ARunHasItsBaseGearRolls()
    {
        Assert.All(Settings.RunRewards, entry => Assert.Equal(new RunRewardGearRolls(1, 1), entry.GearRolls));

        foreach (var kind in new[] { LeagueKind.Eternal, LeagueKind.Pinnacle })
        {
            Assert.Equal(new RunRewardGearRolls(2, 2), Entry(kind).GearRollsByLevelType?["Dungeon"]);
        }

        Assert.Null(Entry(LeagueKind.Casual).GearRollsByLevelType);
    }

    [Fact]
    public void ARarityWeightIsKeyedByARarityName()
    {
        var names = Settings.Rarities.Select(rarity => rarity.Name).ToArray();
        var weights = Settings.RunRewards.SelectMany(entry => entry.RarityWeights?.Keys ?? []).ToArray();

        Assert.NotEmpty(weights);
        Assert.All(weights, rarity => Assert.Contains(rarity, names));
    }

    [Fact]
    public void AStartLevelIsKeyedByASlotName()
    {
        var levels = Settings.Items.ItemTypeStartsDropAtItemLevel;

        Assert.All(levels.Keys, slot => Assert.Contains(slot, Settings.Items.SlotNames.Values));
        Assert.Equal(45, levels["Neck"]);
        Assert.Equal(105, levels["Relic"]);
        Assert.Equal(150, levels["Weapon"]);
    }

    [Fact]
    public void ADynamicItemIsUniqueEquippedWhereItsDefinitionIs()
    {
        var ids = CsvTables.Current([.. CsvTables.ReadTags(Export.Provider)])
            .Where(tag => tag.Table == "ItemID")
            .ToDictionary(tag => tag.Name, tag => tag.NetId, StringComparer.OrdinalIgnoreCase);

        var items = Export.Loaded.Documents
            .Where(row => row.Type == EntityType.Item)
            .ToLookup(row => row.Id, row => row.Body["uniqueEquipped"]?.GetValue<bool>() is true);

        var unique = 0;

        foreach (var asset in AssetRegistry.ReadAssets(Export.Provider)
            .Where(asset => asset.AssetClass.Text == DynamicItemRuleSets.DefinitionClass))
        {
            var definition = Export.Provider.LoadPackageObject<UObject>(AbilityPresentationIndex.PackagePath(asset.ObjectPath));
            var expected = PropertyWalk.Get(definition, HeroItemTable.UniqueField)?.GenericValue is true;
            var readings = items[ids[PropertyWalk.GetString(definition, "ItemID")!]].ToArray();

            Assert.NotEmpty(readings);
            Assert.All(readings, reading => Assert.Equal(expected, reading));

            if (expected) unique++;
        }

        Assert.NotEqual(0, unique);
    }
}
