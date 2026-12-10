namespace FellowshipExtractor.Extraction;

public static class DifficultyLevels
{
    public const string Base = "Base";

    public static IReadOnlyDictionary<int, DifficultyLevel> Named(
        CreatureStats creatures, DungeonScoring scoring, IReadOnlyList<LeagueEntry> leagues)
    {
        var named = new Dictionary<int, DifficultyLevel>();

        foreach (var difficulty in creatures.Scaling.Health.Keys.Order())
        {
            var league = Covering(difficulty, leagues);
            var label = Label(difficulty, league);

            var scaling = league?.GameMode is { } gameMode && creatures.ByGameMode.TryGetValue(gameMode, out var held)
                ? held
                : creatures.Scaling;

            named[difficulty] = new DifficultyLevel
            {
                Name = label.ToLowerInvariant(),
                Label = label,
                Health = scaling.Health[difficulty],
                Damage = scaling.Damage[difficulty],
                MaxDungeonScore = scoring.MaxDungeonScore.TryGetValue(difficulty, out var score) ? score : null,
            };
        }

        var repeated = named.Values.GroupBy(level => level.Name).FirstOrDefault(group => group.Count() > 1);

        if (repeated is not null)
        {
            throw new InvalidOperationException(
                $"Difficulties {string.Join(", ", named.Where(entry => entry.Value.Name == repeated.Key).Select(entry => entry.Key))} " +
                $"are all named '{repeated.Key}'.");
        }

        return named;
    }

    private static LeagueEntry? Covering(int difficulty, IReadOnlyList<LeagueEntry> leagues)
    {
        LeagueEntry? found = null;

        foreach (var league in leagues)
        {
            if (league.Kind is LeagueKind.Pinnacle or LeagueKind.Casual) continue;
            if (!league.Difficulties.Contains(difficulty)) continue;
            if (found is not null && found.MinimumDifficulty >= league.MinimumDifficulty) continue;

            found = league;
        }

        return found;
    }

    private static string Label(int difficulty, LeagueEntry? league) =>
        league is null
            ? Base
            : $"{league.Name} {league.Difficulties.TakeWhile(listed => listed != difficulty).Count() + 1}";
}
