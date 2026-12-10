using System.Globalization;

namespace Fellowship.Codex.Tests;

[Collection(Corpus.Name)]
public sealed class DifficultyTests(Export export)
{
    private SettingsFile Settings => export.Store.Settings;

    private LeagueEntry Eternal =>
        Settings.Leagues.Single(league => league.Kind == LeagueKind.Eternal);

    private IReadOnlyList<LeagueEntry> Casual =>
        [.. Settings.Leagues.Where(league => league.Kind == LeagueKind.Casual)];

    private IReadOnlyList<DungeonDocument> AvailableForCasual =>
        [.. export.Store.Entities.OfType<DungeonDocument>().Where(dungeon => dungeon.AvailableForCasual is true)];

    private IReadOnlyList<DungeonDocument> Dungeons(CreatureDocument creature) =>
        [.. (creature.FoundIn ?? []).SelectMany(found => export.Store.All(found.Type, found.Id)).OfType<DungeonDocument>()];

    [Fact]
    public void The_ladder_labels_every_difficulty_by_the_league_that_covers_it()
    {
        var ladder = Difficulties.Ladder(Settings);

        Assert.Equal(Settings.DifficultyScaling.Count, ladder.Count);

        var eternal = Eternal;

        var opening = ladder.Single(step => step.Difficulty == eternal.MinimumDifficulty);

        Assert.Equal(eternal.Name, opening.League);
        Assert.Equal(1, opening.Step);
        Assert.Equal($"{eternal.Name} 1", opening.Label);

        var closing = ladder.Single(step => step.Difficulty == eternal.MaximumDifficulty);

        Assert.Equal($"{eternal.Name} {eternal.Difficulties.Count}", closing.Label);
    }

    [Fact]
    public void No_casual_league_covers_a_step_of_the_ladder()
    {
        var casual = Settings.Leagues
            .Where(league => league.Kind == LeagueKind.Casual)
            .Select(league => league.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(casual);
        Assert.DoesNotContain(Difficulties.Ladder(Settings), step => casual.Contains(step.League));
    }

    [Fact]
    public void A_difficulty_scaling_entry_is_named_by_its_league_step()
    {
        var eternal = Eternal;

        Assert.Equal(("eternal 1", "Eternal 1"), (Settings.DifficultyScaling[1].Name, Settings.DifficultyScaling[1].Label));
        Assert.Equal("eternal 1", Settings.DifficultyScaling[eternal.MinimumDifficulty].Name);
        Assert.Equal(
            $"Eternal {eternal.Difficulties.Count}",
            Settings.DifficultyScaling[eternal.MaximumDifficulty].Label);
    }

    [Fact]
    public void Health_and_damage_scales_never_fall_as_the_eternal_difficulty_rises()
    {
        var levels = Eternal.Difficulties.Order().Select(difficulty => Settings.DifficultyScaling[difficulty]).ToArray();

        Assert.All(levels.Zip(levels.Skip(1)), pair =>
        {
            Assert.True(pair.Second.Health > pair.First.Health, $"Health falls at {pair.Second.Label}.");
            Assert.True(pair.Second.Damage > pair.First.Damage, $"Damage falls at {pair.Second.Label}.");
        });
    }

    [Fact]
    public void Ancient_koros_at_eternal_2_has_the_health_fellowshiplogs_reports()
    {
        var koros = export.Store.Entities.OfType<CreatureDocument>().Single(row => row.Name == "Ancient Koros");
        var difficulty = Settings.DifficultyScaling.Single(entry => entry.Value.Name == "eternal 2").Key;

        Assert.Equal(298375, Difficulties.Health(koros, Settings, difficulty)!.Value, 298375 * 0.0001);
    }

    [Fact]
    public void A_creature_picks_only_the_difficulties_its_dungeon_runs_at()
    {
        var koros = export.Store.Entities.OfType<CreatureDocument>().Single(row => row.Name == "Ancient Koros");
        var dungeon = export.Store.All(koros.FoundIn![0].Type, koros.FoundIn[0].Id).OfType<DungeonDocument>().Single();

        Assert.Equal(dungeon.Difficulties, export.Store.Ladder(koros).Select(step => step.Difficulty));
        Assert.Equal(dungeon.Difficulties![0], export.Store.Difficulty(null, koros));
    }

    [Fact]
    public void A_dungeon_available_for_casual_picks_only_its_own_difficulties()
    {
        Assert.NotEmpty(Casual);
        Assert.All(Casual, league => Assert.NotEmpty(Settings.DungeonDifficultyScaling[league.GameMode!]));

        Assert.NotEmpty(AvailableForCasual);
        Assert.All(AvailableForCasual, dungeon =>
            Assert.Equal(dungeon.Difficulties, export.Store.Ladder(dungeon).Select(step => step.Difficulty)));
    }

    [Fact]
    public void A_creature_of_a_dungeon_available_for_casual_reads_at_the_lowest_difficulty_of_its_dungeons()
    {
        var creatures = export.Store.Entities.OfType<CreatureDocument>()
            .Select(creature => (Creature: creature, Dungeons: Dungeons(creature)))
            .Where(found => found.Dungeons.Any(dungeon => dungeon.AvailableForCasual is true))
            .ToArray();

        Assert.NotEmpty(creatures);
        Assert.All(creatures, found => Assert.Equal(
            found.Dungeons.SelectMany(dungeon => dungeon.Difficulties ?? []).Min(),
            export.Store.Difficulty(null, found.Creature)));
    }

    [Fact]
    public void Sinthara_at_eternal_3_has_the_health_fellowshiplogs_reports()
    {
        var sinthara = export.Store.Entities.OfType<CreatureDocument>().Single(row => row.Name == "Sinthara");
        var difficulty = Settings.DifficultyScaling.Single(entry => entry.Value.Name == "eternal 3").Key;

        Assert.Equal(662443, Difficulties.Health(sinthara, Settings, difficulty)!.Value, 662443 * 0.0001);
    }

    [Fact]
    public void A_casual_league_adds_its_difficulties_where_the_settings_have_no_scaling_for_its_game_mode()
    {
        var older = Settings with { DungeonDifficultyScaling = new SettingsFile().DungeonDifficultyScaling };
        var casual = Casual.SelectMany(league => league.Difficulties).ToArray();

        Assert.NotEmpty(casual);
        Assert.NotEmpty(AvailableForCasual);
        Assert.All(AvailableForCasual, dungeon => Assert.Equal(
            (dungeon.Difficulties ?? []).Concat(casual).Distinct().Order(),
            Difficulties.Ladder(older, [dungeon]).Select(step => step.Difficulty)));
    }

    [Fact]
    public void A_difficulty_no_ladder_carries_falls_back_to_the_first_one()
    {
        var lowest = Settings.DifficultyScaling.Keys.Min();
        var listed = Eternal.MaximumDifficulty;

        Assert.Equal(lowest, export.Store.Difficulty(null));
        Assert.Equal(lowest, export.Store.Difficulty("nonsense"));
        Assert.Equal(lowest, export.Store.Difficulty("100000"));
        Assert.Equal(listed, export.Store.Difficulty(listed.ToString(CultureInfo.InvariantCulture)));
    }
}
