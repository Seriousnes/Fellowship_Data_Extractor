using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets.Exports;

using Fellowship.SDK.Models;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// The grant of Spirit points for damage dealt and the chance of a Spirit proc. The grant is
/// <c>GA_Shared_Passive_SpiritMechanic</c>'s ubergraph (offsets 107 to 1142) and
/// <c>GEC_Shared_SpiritPointGainCalculation.CalculateBaseMagnitude</c> (offsets 0 to 405). The cap is
/// <c>PostGameplayEffectExecute</c> 0x1450F0BA0 and the chance <c>CRFellowshipCharacter::GetSpiritRefundChance</c>
/// 0x145311670 (build 26320967, <c>docs/hero-threat-targeting-spirit-and-resource-lines.md</c>).
/// </summary>
public static class SpiritPointGains
{
    public const string GrantPackage = "/Game/Abilities/Heroes/Shared/GA_Shared_Passive_SpiritMechanic";
    public const string CalculationPackage = "/Game/Abilities/Heroes/Shared/GEC_Shared_SpiritPointGainCalculation";

    private const string GrantAbility = "GA_Shared_Passive_SpiritMechanic";
    private const string ScalerField = "GainFromDamageScalerRef";
    private const string EffectField = "ResourceGainEffectRef";
    private const string BonusField = "DungeonTimeExpiredBonus";
    private const string TagField = "BaseValueSetByCallerTag";

    private const string Grant =
        "Each hit a hero deals to a character, with TotalHealthChange < 0, gives every party member " +
        "B = V × min(M, D) / M × S Spirit points, then × E when the dungeon timer has expired with the match in " +
        "progress at a qualifying difficulty. SpiritPoints is then clamped to [0, MaxSpiritPoints] with no rounding. " +
        "Healing and a death give none.";

    private const string Chance =
        "A Spirit proc's chance is x / (x + 1) + SpiritRefundChanceFlatIncrease, with x = Spirit × " +
        "SpiritRefundChanceScale of the hero.";

    public static SpiritPointSettings Read(AbstractFileProvider provider, ConstantsTable constants)
    {
        var grant = Defaults(provider, GrantPackage);
        var calculation = Defaults(provider, CalculationPackage);

        var (scaler, scalerRow) = Scalable(grant, ScalerField, constants);
        var (bonus, bonusRow) = Scalable(calculation, BonusField, constants);

        return new SpiritPointSettings
        {
            GrantText = Grant,
            RefundChanceText = Chance,
            Symbols =
            [
                new("V", "the hit target's SpiritPointValue"),
                new("M", "the hit target's MaxHealth"),
                new("D", "the hit's |TotalHealthChange|, its Health damage and absorbed damage together"),
                new("S", "damageScaler"),
                new("E", "timerExpiredMultiplier"),
            ],
            GrantAbility = GrantAbility,
            DamageScaler = scaler,
            DamageScalerRow = scalerRow,
            TimerExpiredMultiplier = bonus,
            TimerExpiredMultiplierRow = bonusRow,
            GainEffect = Leaf(PropertyWalk.GetString(grant, EffectField))
                ?? throw new InvalidOperationException($"{GrantPackage} names no {EffectField}."),
            SetByCallerTag = PropertyWalk.GetString(calculation, TagField)
                ?? throw new InvalidOperationException($"{CalculationPackage} names no {TagField}."),
        };
    }

    private static UObject Defaults(AbstractFileProvider provider, string package)
    {
        if (!provider.TryLoadPackage(package, out var loaded))
        {
            throw new InvalidOperationException($"No container has {package}.");
        }

        return loaded.GetExports().FirstOrDefault(export => export.Name.StartsWith("Default__", StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"{package} has no class default object.");
    }

    private static (double Value, string Row) Scalable(UObject defaults, string field, ConstantsTable constants)
    {
        var scalable = PropertyWalk.GetStruct(defaults, field)
            ?? throw new InvalidOperationException($"{defaults.GetPathName()} sets no {field}.");

        var (value, row) = MagnitudeCalculations.Read(scalable, constants);

        return (value ?? throw new InvalidOperationException($"{defaults.GetPathName()}'s {field} reads no constants row value."),
            row ?? throw new InvalidOperationException($"{defaults.GetPathName()}'s {field} reads no row."));
    }

    private static string? Leaf(string? path) =>
        path?[(path.LastIndexOf('.') + 1)..] is { } leaf && leaf.EndsWith("_C", StringComparison.Ordinal) ? leaf[..^2] : null;
}
