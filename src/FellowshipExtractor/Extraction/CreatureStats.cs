using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets.Exports.Engine;

namespace FellowshipExtractor.Extraction;

public sealed record CreatureAttributes
{
    public double? Health { get; init; }

    public double? Armor { get; init; }

    public double? Resist { get; init; }

    public int? KillScore { get; init; }

    public int? SpiritPoints { get; init; }

    public double? Intellect { get; init; }

    public double? Strength { get; init; }

    public double? Agility { get; init; }

    public double? CritChance { get; init; }

    public double? CritMultiplier { get; init; }

    public double? Haste { get; init; }

    public double? AttackSpeed { get; init; }
}

public sealed record CreatureScaling(
    IReadOnlyDictionary<int, double> Health,
    IReadOnlyDictionary<int, double> Damage);

public sealed class CreatureStats
{
    public const string BaseTable = "CT_CharacterBaseAttributes";
    public const string ScalingTable = "CT_CharacterScalingBaseAttributes";

    public const string DefaultNamespace = "Default";

    private const string BaseHealth = "BasicAttributeSet.BaseHealth";
    private const string HealthMultiplier = "Custom.DefaultBaseHealthMultiplier";
    private const string Armor = "BasicAttributeSet.Armor";
    private const string Resist = "BasicAttributeSet.Resist";
    private const string KillScore = "CRNpcAttributeSet.KillScore";
    private const string SpiritPoints = "CRNpcAttributeSet.SpiritPointValue";
    private const string HealthScale = "BasicAttributeSet.DifficultyHealthScale";
    private const string DamageScale = "BasicAttributeSet.DifficultyDamageScale";
    private const string Intellect = "BasicAttributeSet.Intellect";
    private const string Strength = "BasicAttributeSet.Strength";
    private const string Agility = "BasicAttributeSet.Agility";
    private const string CritChance = "BasicAttributeSet.CritChance";
    private const string CritMultiplier = "BasicAttributeSet.CritMultiplier";
    private const string Haste = "BasicAttributeSet.Haste";
    private const string AttackSpeed = "BasicAttributeSet.AttackSpeed";

    /// <summary>
    /// The base and current value of <c>Haste</c> (+0xF8) from the <c>CRBasicAttributeSet</c> constructor, for a
    /// character with no row. Shipping exe 26320967: constructor 0x1450BB750, stores 0x1450BB89E and 0x1450BB8A8.
    /// </summary>
    public const double ConstructorHaste = 1;

    /// <summary>
    /// The base and current value of <c>AttackSpeed</c> (+0x2A8) from the same constructor, stores 0x1450BBABE and
    /// 0x1450BBAC8. No character has a row.
    /// </summary>
    public const double ConstructorAttackSpeed = 1;

    private readonly Dictionary<string, double> _base = new(StringComparer.OrdinalIgnoreCase);

    private readonly double _defaultBaseHealth;

    // A creature at a difficulty has the scaling of the curve key one above it. Wraithtide Vault runs at
    // difficulty 47 and not 48, and Deathless Katrine at Eternal 27 there logs the health of key 48.
    public const int CurveKeyAboveDifficulty = 1;

    public CreatureScaling Scaling { get; }

    public IReadOnlyDictionary<string, CreatureScaling> ByGameMode { get; }

    public int Namespaces { get; }

    public int BothHealthRows { get; }

    private readonly HashSet<string> _healthless = new(StringComparer.OrdinalIgnoreCase);

    public int Healthless => _healthless.Count;

    public CreatureStats(AbstractFileProvider provider, Leagues leagues)
    {
        var attributes = CurveRows.Load(
            provider, BaseTable, "how much health, armor, resist, kill score and spirit points a creature has");

        var namespaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (rowName, row) in attributes.RowMap)
        {
            if (CurveRows.First(row) is not { } value) continue;

            _base[rowName.Text] = value;

            var namespaced = rowName.Text.IndexOf('.');
            if (namespaced > 0) namespaces.Add(rowName.Text[..namespaced]);
        }

        Namespaces = namespaces.Count;

        BothHealthRows = namespaces.Count(scope =>
            _base.ContainsKey($"{scope}.{BaseHealth}") && _base.ContainsKey($"{scope}.{HealthMultiplier}"));

        _defaultBaseHealth = _base.TryGetValue($"{DefaultNamespace}.{BaseHealth}", out var shipped)
            ? shipped
            : throw new InvalidOperationException(
                $"{BaseTable} has no {DefaultNamespace}.{BaseHealth} row, so every creature that states only a " +
                "health multiplier would multiply a number nothing states.");

        var scaling = CurveRows.Load(
            provider, ScalingTable, "how far a creature's health and damage climb with difficulty");

        Scaling = Scaled(scaling, DefaultNamespace, leagues.Listed);

        var byGameMode = new Dictionary<string, CreatureScaling>(StringComparer.Ordinal);

        foreach (var gameMode in leagues.GameModes)
        {
            int[] listed =
            [
                .. leagues.All.Where(league => league.GameMode == gameMode)
                    .SelectMany(league => league.Difficulties)
                    .Distinct()
                    .Order(),
            ];

            if (listed.Length == 0) continue;

            byGameMode[gameMode] = Scaled(scaling, Group(scaling, gameMode), listed);
        }

        ByGameMode = byGameMode;
    }

    private static string Group(UCurveTable table, string gameMode) =>
        table.RowMap.Any(entry => entry.Key.Text.Equals($"{gameMode}.{HealthScale}", StringComparison.OrdinalIgnoreCase))
            ? gameMode
            : DefaultNamespace;

    private static CreatureScaling Scaled(UCurveTable table, string group, IEnumerable<int> difficulties) =>
        new(ByDifficulty(table, group, HealthScale, difficulties), ByDifficulty(table, group, DamageScale, difficulties));

    private static IReadOnlyDictionary<int, double> ByDifficulty(
        UCurveTable table, string group, string attribute, IEnumerable<int> difficulties)
    {
        var wanted = $"{group}.{attribute}";

        var row = table.RowMap.FirstOrDefault(entry =>
            entry.Key.Text.Equals(wanted, StringComparison.OrdinalIgnoreCase)).Value
            ?? throw new InvalidOperationException(
                $"{ScalingTable} has no {wanted} row, so a creature's reading at a difficulty other than " +
                "the first has no curve behind it.");

        var steps = CurveRows.Keys(row);

        if (steps.Count == 0)
        {
            throw new InvalidOperationException(
                $"{ScalingTable}'s {wanted} row read back with no keys, so every difficulty would scale the same.");
        }

        var byDifficulty = new Dictionary<int, double>(steps.Count);
        foreach (var difficulty in difficulties)
        {
            byDifficulty[difficulty] = CurveRows.Evaluate(steps, difficulty + CurveKeyAboveDifficulty);
        }

        return byDifficulty;
    }

    public CreatureAttributes? For(string characterId)
    {
        var health = Health(characterId);

        var attributes = new CreatureAttributes
        {
            Health = health,
            Armor = Row(characterId, Armor),
            Resist = Row(characterId, Resist),
            KillScore = Ordinal(characterId, KillScore),
            SpiritPoints = Ordinal(characterId, SpiritPoints),
            Intellect = Shared(characterId, Intellect),
            Strength = Shared(characterId, Strength),
            Agility = Shared(characterId, Agility),
            CritChance = Shared(characterId, CritChance),
            CritMultiplier = Shared(characterId, CritMultiplier),
            Haste = Shared(characterId, Haste) ?? ConstructorHaste,
            AttackSpeed = Shared(characterId, AttackSpeed) ?? ConstructorAttackSpeed,
        };

        if (attributes is { Health: null, Armor: null, Resist: null, KillScore: null, SpiritPoints: null })
        {
            return null;
        }

        if (health is null) _healthless.Add(characterId);

        return attributes;
    }

    private double? Health(string characterId) =>
        Row(characterId, BaseHealth)
        ?? (Row(characterId, HealthMultiplier) is { } multiplier ? _defaultBaseHealth * multiplier : null);

    private double? Row(string characterId, string attribute) =>
        _base.TryGetValue($"{characterId}.{attribute}", out var value) ? value : null;

    private double? Shared(string characterId, string attribute) =>
        Row(characterId, attribute) ?? Row(DefaultNamespace, attribute);

    private int? Ordinal(string characterId, string attribute) =>
        Row(characterId, attribute) is { } value ? (int)value : null;
}
