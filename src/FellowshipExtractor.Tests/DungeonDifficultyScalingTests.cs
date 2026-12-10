using CUE4Parse.UE4.Assets.Exports.Engine;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class DungeonDifficultyScalingTests
{
    private const string HealthScale = "BasicAttributeSet.DifficultyHealthScale";
    private const string DamageScale = "BasicAttributeSet.DifficultyDamageScale";
    private const int Digits = 6;

    private static SettingsFile Settings => Export.Loaded.Settings;

    private static UCurveTable Table() => CurveRows.Load(
        Export.Provider, CreatureStats.ScalingTable, "how far a creature's health and damage climb with difficulty");

    private static IReadOnlyList<CurveKey>? Keys(UCurveTable table, string group, string attribute) =>
        table.RowMap.FirstOrDefault(entry => entry.Key.Text.Equals($"{group}.{attribute}", StringComparison.OrdinalIgnoreCase)).Value
            is { } row
            ? CurveRows.Keys(row)
            : null;

    [Fact]
    public void EachGameModesRowsAreItsGroupAtTheKeyAboveTheDifficulty()
    {
        var table = Table();

        Assert.NotEmpty(Settings.DungeonDifficultyScaling);
        Assert.All(Settings.DungeonDifficultyScaling, gameMode =>
        {
            var group = Keys(table, gameMode.Key, HealthScale) is null ? CreatureStats.DefaultNamespace : gameMode.Key;
            var health = Keys(table, group, HealthScale)!;
            var damage = Keys(table, group, DamageScale)!;

            Assert.NotEmpty(gameMode.Value);
            Assert.All(gameMode.Value, row =>
            {
                var key = row.Key + CreatureStats.CurveKeyAboveDifficulty;

                Assert.Equal(CurveRows.Evaluate(health, key), row.Value.HealthMultiplier);
                Assert.Equal(CurveRows.Evaluate(damage, key), row.Value.DamageMultiplier);
            });
        });
    }

    [Fact]
    public void AGameModeHasTheDifficultiesItsLeaguesList()
    {
        var expected = Settings.Leagues
            .Where(league => league.GameMode is not null)
            .GroupBy(league => league.GameMode!, StringComparer.Ordinal)
            .ToDictionary(
                gameMode => gameMode.Key,
                gameMode => gameMode.SelectMany(league => league.Difficulties).Distinct().Order().ToArray(),
                StringComparer.Ordinal);

        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), Settings.DungeonDifficultyScaling.Keys.Order(StringComparer.Ordinal));
        Assert.All(expected, gameMode =>
            Assert.Equal(gameMode.Value, Settings.DungeonDifficultyScaling[gameMode.Key].Keys.Order()));
    }

    [Fact]
    public void ADifficultyLevelHasTheMultipliersOfTheGameModeOfTheLeagueItIsNamedFor()
    {
        var named = Settings.Leagues
            .Where(league => league.GameMode is not null && league.Kind is not (LeagueKind.Pinnacle or LeagueKind.Casual))
            .ToArray();

        Assert.NotEmpty(named);
        Assert.All(named, league => Assert.All(league.Difficulties, difficulty =>
        {
            var level = Settings.DifficultyScaling[difficulty];
            var scaling = Settings.DungeonDifficultyScaling[league.GameMode!][difficulty];

            Assert.StartsWith(league.Name, level.Label, StringComparison.Ordinal);
            Assert.Equal(scaling.HealthMultiplier, level.Health);
            Assert.Equal(scaling.DamageMultiplier, level.Damage);
        }));
    }

    [Theory]
    [InlineData("Casual", 1, 1, 1)]
    [InlineData("Eternal", 1, 2.6, 2.6)]
    [InlineData("Pinnacle", 14, 59.218353, 55.31)]
    public void ADifficultyHasItsMultipliers(string gameMode, int difficulty, double health, double damage)
    {
        var scaling = Settings.DungeonDifficultyScaling[gameMode][difficulty];

        Assert.Equal(health, scaling.HealthMultiplier, Digits);
        Assert.Equal(damage, scaling.DamageMultiplier, Digits);
    }
}
