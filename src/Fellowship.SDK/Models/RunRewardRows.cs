using System.Text.Json.Serialization;

using Fellowship.SDK.Models;

namespace Fellowship.SDK;

/// <summary>
/// Gear rows of one run reward table. The time of each curve point is a difficulty in <see cref="Leagues"/>. A curve is
/// null where the table has no row for it.
/// </summary>
public sealed record RunRewardEntry(
    [property: JsonConverter(typeof(JsonStringEnumConverter<LeagueKind>))] LeagueKind Kind,
    string Table)
{
    public IReadOnlyList<RunRewardLeague> Leagues { get; init; } = [];

    public RunRewardItemLevels? ItemLevel { get; init; }

    /// <summary>Item levels a casual run adds, up to <see cref="ItemLevelCap"/>.</summary>
    public RunRewardItemLevels? ItemLevelIncrease { get; init; }

    public Curve? ItemLevelCap { get; init; }

    /// <summary>Weights by <see cref="RarityEntry.Name"/>.</summary>
    public IReadOnlyDictionary<string, Curve>? RarityWeights { get; init; }

    /// <summary>Gear rolls of a run before <see cref="ExtraGearRolls"/>, from the shipping binary.</summary>
    public RunRewardGearRolls GearRolls { get; init; } = new(0, 0);

    /// <summary>
    /// Gear rolls in place of <see cref="GearRolls"/>, by <see cref="Documents.DungeonDocument.LevelType"/>.
    /// </summary>
    public IReadOnlyDictionary<string, RunRewardGearRolls>? GearRollsByLevelType { get; init; }

    /// <summary>Low gear rolls added to <see cref="GearRolls"/>, rounded down.</summary>
    public Curve? ExtraGearRolls { get; init; }
}

/// <summary>Rolls at the Low and at the High item level.</summary>
public sealed record RunRewardGearRolls(int Low, int High);

/// <summary>A league by its <see cref="LeagueEntry.Name"/> and <see cref="LeagueEntry.Tag"/>, with the difficulties its table is read at.</summary>
public sealed record RunRewardLeague(string Name, string Tag, IReadOnlyList<int> Difficulties);

public sealed record RunRewardItemLevels
{
    public Curve? Low { get; init; }

    public Curve? High { get; init; }

    public Curve? Legendary { get; init; }
}
