using System.Globalization;

using CUE4Parse.FileProvider;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Objects;

namespace FellowshipExtractor.Extraction;

public sealed class Leagues
{
    public const string RowStructure = "/Script/fellowship.CRGameFinderLeague";

    private const string NameField = "Name";
    private const string TagField = "LeagueID";
    private const string KindField = "Type";
    private const string MinimumField = "MinimumDifficulty";
    private const string MaximumField = "MaximumDifficulty";
    private const string DifficultiesField = "Difficulties";
    private const string EnumScope = "::";
    private const string ModeEnum = "ECRGameFinderMode";
    private const string ModifiersField = "GlobalLeagueModifiers";
    private const string CasualModifier = "Modifiers.Dungeon.Casual.";
    private const string BucketDifficultyField = "Difficulty";

    public const string DungeonGameModeEnum = "EDungeonGameMode";

    private static readonly string[] BucketFields = ["RankedBuckets", "EternalBuckets", "PinnacleBuckets"];

    private readonly List<LeagueEntry> _entries = [];
    private readonly List<string> _unreached = [];
    private readonly SortedSet<int> _listed = [];
    private readonly SortedSet<int> _matched = [];
    private readonly Dictionary<string, int> _casualTiers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<int>> _buckets = new(StringComparer.Ordinal);

    public IReadOnlySet<int> Listed => _listed;

    public IReadOnlySet<int> Matched => _matched;

    public IReadOnlyList<LeagueEntry> All => _entries;

    public IReadOnlyList<string> Unreached => _unreached;

    public IReadOnlyList<LeagueKindEntry> Kinds { get; }

    public IReadOnlyList<string> GameModes { get; }

    public int Count => _entries.Count;

    public int Ceiling => _entries.Count == 0 ? 0 : _entries.Max(league => league.MaximumDifficulty);

    public Leagues(AbstractFileProvider provider, IReadOnlyList<FAssetData> assets)
    {
        var rows = new List<(string Row, IPropertyHolder Fields)>();
        string? enumName = null;

        foreach (var objectPath in TableFinder.ByRowStructure(assets, RowStructure))
        {
            if (!provider.TryLoadPackageObject<UDataTable>(
                AbilityPresentationIndex.PackagePath(objectPath), out var table)) continue;

            foreach (var (rowName, row) in table.RowMap)
            {
                rows.Add((rowName.Text, row));

                if (PropertyWalk.AsString(PropertyWalk.Get(row, KindField)?.GenericValue) is { } text &&
                    text.IndexOf(EnumScope, StringComparison.Ordinal) is var scope and > 0)
                {
                    enumName ??= text[..scope];
                }
            }
        }

        if (rows.Count == 0)
        {
            throw new InvalidOperationException(
                $"No table of {RowStructure} rows in the build, so nothing states which difficulties a league " +
                "covers and every difficulty would be an unnamed number.");
        }

        var mappings = provider.MappingsContainer?.MappingsForGame
            ?? throw new InvalidOperationException($"No mappings are loaded, so nothing names a league's {KindField}.");

        if (enumName is null)
        {
            throw new InvalidOperationException(
                $"No {RowStructure} row writes its {KindField} as an enum member, so nothing names the enum a " +
                "league's kind is read from.");
        }

        var members = EnumOrdinals.Members(mappings, enumName);
        var modes = new HashSet<string>(EnumOrdinals.Members(mappings, ModeEnum).Values, StringComparer.Ordinal);

        GameModes =
        [
            .. EnumOrdinals.Members(mappings, DungeonGameModeEnum).OrderBy(member => member.Key)
                .Select(member => member.Value),
        ];

        var gameModes = new HashSet<string>(GameModes, StringComparer.Ordinal);

        Kinds =
        [
            .. members.OrderBy(member => member.Key)
                .Select(member => new LeagueKindEntry(member.Value, (int)member.Key)),
        ];

        foreach (var (rowName, row) in rows)
        {
            if (PropertyWalk.AsOrdinal(PropertyWalk.Get(row, KindField)?.GenericValue) is { } ordinal &&
                members.TryGetValue(ordinal, out var member) &&
                !modes.Contains(member))
            {
                _unreached.Add(rowName);
                continue;
            }

            if (Read(rowName, row, members, enumName, gameModes) is not { } league) continue;

            int[] buckets = [.. Buckets(row, league).Distinct()];

            _entries.Add(league);
            _listed.UnionWith(league.Difficulties);
            _matched.UnionWith(buckets);
            _buckets[league.Row] = buckets;
            if (league.Kind == LeagueKind.Casual) _casualTiers[league.Row] = CasualTier(rowName, row);
        }

        _entries.Sort((left, right) => left.MinimumDifficulty.CompareTo(right.MinimumDifficulty));
    }

    public IReadOnlySet<int> Of(LeagueKind kind) =>
        _entries.Where(league => league.Kind == kind).SelectMany(league => league.Difficulties).ToHashSet();

    public IReadOnlyList<int> Buckets(LeagueEntry league) => _buckets.GetValueOrDefault(league.Row, []);

    /// <summary>
    /// Difficulties the league's run reward table is read at. <c>CRCasualDroptableGenerator</c> reads the casual table at
    /// a <c>CasualRewardTier</c> of 1 to 3 by league, and every casual league lists difficulty 1.
    /// </summary>
    public IReadOnlyList<int> RewardDifficulties(LeagueEntry league) =>
        league.Kind == LeagueKind.Casual ? [_casualTiers[league.Row]] : league.Difficulties;

    private static int CasualTier(string rowName, IPropertyHolder row)
    {
        var modifiers = PropertyWalk.Get(row, ModifiersField)?.GenericValue is UScriptArray listed
            ? listed.Properties.Select(entry => PropertyWalk.AsString(entry?.GenericValue)).OfType<string>()
            : [];

        int[] tiers =
        [
            .. modifiers
                .Where(tag => tag.StartsWith(CasualModifier, StringComparison.Ordinal))
                .Select(tag => int.Parse(tag[CasualModifier.Length..], CultureInfo.InvariantCulture)),
        ];

        return tiers is [var tier]
            ? tier
            : throw new InvalidOperationException(
                $"{RowStructure} row {rowName} has {tiers.Length} {CasualModifier} tags in {ModifiersField}, so its " +
                "reward tier is unknown.");
    }

    private static LeagueEntry? Read(
        string row,
        IPropertyHolder table,
        IReadOnlyDictionary<long, string> members,
        string enumName,
        IReadOnlySet<string> gameModes)
    {
        if (PropertyWalk.GetString(table, NameField) is not { Length: > 0 } named) return null;
        if (PropertyWalk.GetString(table, TagField) is not { Length: > 0 } tag) return null;

        var kind = PropertyWalk.AsOrdinal(PropertyWalk.Get(table, KindField)?.GenericValue);

        if (kind is null || !members.ContainsKey(kind.Value))
        {
            throw new InvalidOperationException(
                $"{RowStructure} row {row} states {KindField} {kind?.ToString() ?? "nothing"}, and {enumName} has " +
                "no member at it.");
        }

        return new LeagueEntry(row, named, tag, (LeagueKind)kind.Value)
        {
            MinimumDifficulty = PropertyWalk.AsOrdinal(PropertyWalk.Get(table, MinimumField)?.GenericValue) ?? 0,
            MaximumDifficulty = PropertyWalk.AsOrdinal(PropertyWalk.Get(table, MaximumField)?.GenericValue) ?? 0,
            Difficulties = Steps(table),
            GameMode = gameModes.Contains(members[kind.Value]) ? members[kind.Value] : null,
        };
    }

    private static IEnumerable<int> Buckets(IPropertyHolder row, LeagueEntry league)
    {
        foreach (var field in BucketFields)
        {
            if (PropertyWalk.Get(row, field)?.GenericValue is not UScriptArray buckets) continue;

            foreach (var bucket in buckets.Properties)
            {
                if (bucket?.GenericValue is not FScriptStruct { StructType: IPropertyHolder held }) continue;

                var step = PropertyWalk.AsOrdinal(PropertyWalk.Get(held, BucketDifficultyField)?.GenericValue) ?? 0;

                if (step < 0 || step >= league.Difficulties.Count)
                {
                    throw new InvalidOperationException(
                        $"{RowStructure} row {league.Row} has a {field} entry at step {step}, and the league lists " +
                        $"{league.Difficulties.Count} difficulties.");
                }

                yield return league.Difficulties[step];
            }
        }
    }

    private static IReadOnlyList<int> Steps(IPropertyHolder table) =>
        PropertyWalk.Get(table, DifficultiesField)?.GenericValue is UScriptArray listed
            ? [.. listed.Properties.Select(step => PropertyWalk.AsOrdinal(step?.GenericValue)).OfType<int>()]
            : [];
}
