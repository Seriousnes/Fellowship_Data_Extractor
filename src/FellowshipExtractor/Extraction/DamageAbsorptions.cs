using System.Globalization;

using CUE4Parse.FileProvider;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// The split of one hit between the target's absorption effects and its Health. The rule is the shipping binary's
/// (build 27271866: damage driver 0x14508F330, absorption routine 0x145096C30, deduction crit 0x14508B470; build
/// 26320967: combat log writer 0x145296FB0). The deduction crit scaler is a config value of <c>CRCharacterBase</c>.
/// </summary>
public static class DamageAbsorptions
{
    public const string CharacterSection = "/Script/fellowship.CRCharacterBase";

    private const string DeductionCritScalerKey = "DefaultAbsorbDeductionCritScaler";

    public static DamageAbsorption Read(AbstractFileProvider provider)
    {
        var config = ConfigIni.Read(provider, ItemSettings.ConfigPath, CharacterSection);
        var text = config.Text(DeductionCritScalerKey);

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var critScaler))
        {
            throw new InvalidOperationException(
                $"[{CharacterSection}] in {config.Path} sets {DeductionCritScalerKey} to '{text}', not a number.");
        }

        return new DamageAbsorption
        {
            DisplayText =
                "The effects with the tag split the hit after mitigation and DamageMitigationScale, in order of " +
                "capacity, least first. " +
                "Capacity is pool ÷ (consumption scaler × crit factor). Each pass gives every effect the share " +
                "S ÷ n. When the least capacity is above the share, every effect absorbs the share, its pool " +
                "loses share × consumption scaler × crit factor, and the hit is absorbed. Otherwise the effect of " +
                "least capacity absorbs its capacity and ends, and the rest of the hit ÷ DamageMitigationScale goes " +
                "through mitigation and the effects left again. At an S of 0 no effect absorbs. Health loses " +
                "max(round(T × DamageMitigationScale) − A, 0), and a hook's change rounds the loss again. A value " +
                "above 0 rounding to 0 is 1. " +
                "The crit factor is one roll for each effect and hit, with chance 2c ÷ (1 + c).",
            LoggedAmountText =
                "amount = clamp(|H + A| − absorption left, 0, Health − MinHealth). hitPoints = Health before the " +
                "hit − amount. absorption = the sum of the pools after the hit. absorbed = A + the reductions of " +
                "the hooks after the effects. The amount of each DAMAGE_ABSORBED line is the damage one effect absorbed.",
            PoolText =
                "pool = M × S × I × O × (1 + X) × P when the effect becomes active. S is 1 with useAscensionScaling " +
                "false. I, O and 1 + X are 1 with useAbsorptionMultipliers false, and 1 + X is 1 for an instigator " +
                "that is no hero. An application to the effect's stack keeps the pool, restarts the duration and " +
                "replaces the spec, so the consumption scaler is the new spec's.",
            Symbols =
            [
                new("M", "the effect's AbsorbMagnitude"),
                new("S", "the row GlobalAscensionReduceAbsorptionScalerKey names, " +
                         "Ascensions.ReducedHealingAndAbsorb.WhenNotApplied.AbsorbScaler; left out for an instigator " +
                         "with HeroModifier.ReduceHealingAndAbsorb and in a Stronghold"),
                new("I", "IncomingAbsorptionMultiplier of the target"),
                new("O", "OutgoingAbsorptionMultiplier of the instigator"),
                new("X", "Expertise of the instigator"),
                new("P", "the power scale of casualPowerScaling CasterStats: 1 unless the dungeon's power scaling is active"),
                new("D", "damage left of the hit after mitigation"),
                new("S", "D × max(DamageMitigationScale, 0)"),
                new("n", "number of effects with the tag on the target"),
                new("T", "damage absorbed plus damage left when the passes end, both before DamageMitigationScale"),
                new("A", "damage absorbed by the effects, after DamageMitigationScale"),
                new("H", "Health lost, after the hooks"),
                new("c", "CritChance of the effect's instigator"),
            ],
            EffectTag = "EffectType.Absorption",
            PoolMagnitude = "SetByCaller.System.EffectAbsorptionPool",
            ConsumptionScalerMagnitude = "SetByCaller.System.EffectAbsorptionConsumptionScaler",
            DefaultConsumptionScaler = 1,
            DeductionCritScaler = critScaler,
            CritChanceAttribute = "CritChance",
            MostPasses = 30,
        };
    }
}
