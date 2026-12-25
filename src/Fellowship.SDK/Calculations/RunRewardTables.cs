using Fellowship.SDK.Documents;
using Fellowship.SDK.Models;

namespace Fellowship.SDK.Calculations;

/// <summary>Rewards shared by the difficulties <see cref="From"/> to <see cref="To"/>.</summary>
public sealed record RunRewardRow(int From, int To)
{
    public double Low { get; init; }

    public double High { get; init; }

    /// <summary>Null where the Legendary weight is 0.</summary>
    public double? Legendary { get; init; }

    /// <summary>Gear rolls with the extra rolls, in the order of the level types.</summary>
    public IReadOnlyList<RunRewardGearRolls> GearRolls { get; init; } = [];

    /// <summary>Weights in the order of the rarities.</summary>
    public IReadOnlyList<double> Weights { get; init; } = [];

    public bool SameRewards(RunRewardRow other) =>
        Low.Equals(other.Low) && High.Equals(other.High) && Legendary.Equals(other.Legendary) &&
        GearRolls.SequenceEqual(other.GearRolls) && Weights.SequenceEqual(other.Weights);
}

public sealed record ItemTypeStartLevel(string Slot, int ItemLevel, int? Difficulty);

public static class RunRewardTables
{
    private const int Decimals = 4;

    /// <summary>Level types of the dungeons in the entry's leagues.</summary>
    public static IReadOnlyList<string> LevelTypes(RunRewardEntry entry, IEnumerable<DungeonDocument> dungeons)
    {
        var tags = entry.Leagues.Select(league => league.Tag).ToHashSet(StringComparer.Ordinal);

        return
        [
            .. dungeons
                .Where(dungeon => (dungeon.LeagueDifficulties ?? []).Any(league => tags.Contains(league.LeagueID)))
                .Select(dungeon => dungeon.LevelType)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .OrderByDescending(type => Base(entry, type).Low)
                .ThenBy(type => type, StringComparer.Ordinal),
        ];
    }

    /// <summary>Rarities with a weight above 0 at one of the entry's difficulties.</summary>
    public static IReadOnlyList<RarityEntry> Rarities(RunRewardEntry entry, SettingsFile settings) =>
    [
        .. settings.Rarities
            .Where(rarity => Difficulties(entry).Any(difficulty => Weight(entry, rarity, difficulty) > 0))
            .OrderBy(rarity => rarity.Tier),
    ];

    public static RunRewardGearRolls GearRolls(RunRewardEntry entry, string levelType, int difficulty)
    {
        var rolls = Base(entry, levelType);

        return rolls with { Low = rolls.Low + (int)Math.Floor(At(entry.ExtraGearRolls, difficulty) ?? 0) };
    }

    /// <summary>Consecutive difficulties with equal rewards share a row.</summary>
    public static IReadOnlyList<RunRewardRow> Rows(
        RunRewardEntry entry, IReadOnlyList<string> levelTypes, IReadOnlyList<RarityEntry> rarities)
    {
        var rows = new List<RunRewardRow>();

        foreach (var difficulty in Difficulties(entry))
        {
            var row = new RunRewardRow(difficulty, difficulty)
            {
                Low = At(entry.ItemLevel?.Low, difficulty) ?? 0,
                High = At(entry.ItemLevel?.High, difficulty) ?? 0,
                Legendary = rarities.Any(rarity =>
                    rarity.Tier == (int)Rarity.Legendary && Weight(entry, rarity, difficulty) > 0)
                    ? At(entry.ItemLevel?.Legendary, difficulty)
                    : null,
                GearRolls = [.. levelTypes.Select(type => GearRolls(entry, type, difficulty))],
                Weights = [.. rarities.Select(rarity => Weight(entry, rarity, difficulty))],
            };

            if (rows.Count > 0 && rows[^1].SameRewards(row)) rows[^1] = rows[^1] with { To = difficulty };
            else rows.Add(row);
        }

        return rows;
    }

    /// <summary>Each start level with the first difficulty whose High item level is at least that level.</summary>
    public static IReadOnlyList<ItemTypeStartLevel> StartLevels(ItemSettingsFile items, RunRewardEntry entry) =>
    [
        .. items.ItemTypeStartsDropAtItemLevel
            .OrderBy(start => start.Value)
            .Select(start => new ItemTypeStartLevel(
                start.Key,
                start.Value,
                Difficulties(entry)
                    .Where(difficulty => At(entry.ItemLevel?.High, difficulty) >= start.Value)
                    .Select(difficulty => (int?)difficulty)
                    .FirstOrDefault())),
    ];

    public static double? At(Curve? curve, int difficulty) =>
        curve is null ? null : Math.Round(CurveReading.At(curve, difficulty), Decimals);

    private static IEnumerable<int> Difficulties(RunRewardEntry entry) =>
        entry.Leagues.SelectMany(league => league.Difficulties).Distinct().Order();

    private static RunRewardGearRolls Base(RunRewardEntry entry, string levelType) =>
        entry.GearRollsByLevelType?.GetValueOrDefault(levelType) ?? entry.GearRolls;

    private static double Weight(RunRewardEntry entry, RarityEntry rarity, int difficulty) =>
        At(entry.RarityWeights?.GetValueOrDefault(rarity.Name), difficulty) ?? 0;
}
