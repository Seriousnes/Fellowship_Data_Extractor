using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets.Exports.Engine;

using Fellowship.SDK.Models;

namespace FellowshipExtractor.Extraction;

public static class RunRewards
{
    public const string Section = "/Script/fellowship.CRItemStaticDataSubsystem";

    private const string PathKeySuffix = "RunRewardTablePath";
    private const string ItemLevelRow = "Gear.ItemLevel.";
    private const string IncreaseRow = "Gear.ItemLevelIncrease.";
    private const string CapRow = ItemLevelRow + "Cap";
    private const string RarityRow = "Gear.Rarity.";
    private const string ExtraRollsRow = "ExtraGearRolls";
    private const string DungeonLevelType = "Dungeon";

    /// <summary>
    /// Base rolls of <c>UCRContractSuccessDroptableGenerator::CreateHeroItemGroups</c> and the casual droptable in the
    /// shipping binary. docs/run-rewards.md has the addresses.
    /// </summary>
    private static readonly RunRewardGearRolls BaseRolls = new(1, 1);

    private static readonly IReadOnlyDictionary<string, RunRewardGearRolls> BaseRollsByLevelType =
        new Dictionary<string, RunRewardGearRolls>(StringComparer.Ordinal) { [DungeonLevelType] = new(2, 2) };

    public static IReadOnlyList<RunRewardEntry> Read(AbstractFileProvider provider, Leagues leagues, RarityNames rarities)
    {
        var config = ConfigIni.Read(provider, ItemSettings.ConfigPath, Section);

        return
        [
            .. leagues.All.GroupBy(league => league.Kind).OrderBy(kind => kind.Key)
                .Select(kind => Read(
                    provider, config.Text(kind.Key + PathKeySuffix).Trim('"'), kind.Key,
                    [.. kind.Select(league => new RunRewardLeague(
                        league.Name, league.Tag, leagues.RewardDifficulties(league)))],
                    rarities)),
        ];
    }

    private static RunRewardEntry Read(
        AbstractFileProvider provider,
        string path,
        LeagueKind kind,
        IReadOnlyList<RunRewardLeague> leagues,
        RarityNames rarities)
    {
        if (!provider.TryLoadPackageObject<UCurveTable>(AbilityPresentationIndex.PackagePath(path), out var table))
        {
            throw new InvalidOperationException($"No curve table loads from {path}.");
        }

        var rows = table.RowMap.Keys.Select(row => row.Text).ToArray();

        Curve? Row(string name) => rows.Contains(name, StringComparer.Ordinal) ? CurveReader.Read(provider, path, name) : null;

        RunRewardItemLevels? Levels(string prefix) =>
            new RunRewardItemLevels
            {
                Low = Row(prefix + "Low"),
                High = Row(prefix + "High"),
                Legendary = Row(prefix + "Legendary"),
            } is var levels && levels != new RunRewardItemLevels() ? levels : null;

        var weights = rows.Where(row => row.StartsWith(RarityRow, StringComparison.Ordinal))
            .Select(row => (Row: row, Tier: rarities.Tier(row[RarityRow.Length..])
                ?? throw new InvalidOperationException($"{path} has a row {row}, and no rarity has that name.")))
            .OrderBy(row => row.Tier)
            .ToDictionary(row => rarities.Label(row.Tier)!, row => Row(row.Row)!, StringComparer.Ordinal);

        var entry = new RunRewardEntry(kind, AbilityPresentationIndex.AssetName(path))
        {
            Leagues = leagues,
            ItemLevel = Levels(ItemLevelRow),
            ItemLevelIncrease = Levels(IncreaseRow),
            ItemLevelCap = Row(CapRow),
            RarityWeights = weights.Count > 0 ? weights : null,
            GearRolls = BaseRolls,
            GearRollsByLevelType = kind == LeagueKind.Casual ? null : BaseRollsByLevelType,
            ExtraGearRolls = Row(ExtraRollsRow),
        };

        return entry is { ItemLevel: null, ItemLevelIncrease: null }
            ? throw new InvalidOperationException($"{path} has no gear item level row.")
            : entry;
    }
}
