using System.Globalization;

using CUE4Parse.FileProvider;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// The duration an effect restarts with when its stack refreshes. The rule is the shipping binary's (build 26320967:
/// refresh routine 0x1452D7CD0, vtable 0x148AB98B8 +0x958, tag globals 0x14A3C9F18 and 0x14A3C9F20). The limit is a
/// config value of <c>CRAbilitySystemGlobals</c>.
/// </summary>
public static class EffectDurationRefreshes
{
    public const string GlobalsSection = "/Script/fellowship.CRAbilitySystemGlobals";

    private const string CarryOverLimitKey = "GameplayEffectRefreshDurationCarryOverLimit";

    public static EffectDurationRefresh Read(AbstractFileProvider provider)
    {
        var config = ConfigIni.Read(provider, ItemSettings.ConfigPath, GlobalsSection);
        var text = config.Text(CarryOverLimitKey);

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var limit))
        {
            throw new InvalidOperationException(
                $"[{GlobalsSection}] in {config.Path} sets {CarryOverLimitKey} to '{text}', not a number.");
        }

        return new EffectDurationRefresh
        {
            DisplayText =
                "A refreshed effect with the carry-over tag and without the excluded tag restarts at " +
                "D + clamp(D × L, 0, R). Any other refreshed effect restarts at D.",
            Symbols =
            [
                new("D", "the effect's duration"),
                new("L", "the carry-over limit"),
                new("R", "the effect's time remaining at the refresh"),
            ],
            CarryOverTag = "EffectLogic.CarryOverDuration",
            ExcludedTag = "EffectLogic.Proc",
            CarryOverLimit = limit,
        };
    }
}
