using CUE4Parse.MappingsProvider;
using CUE4Parse.UE4.Assets.Exports;

using Fellowship.SDK.Models;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// The pool flags of an effect's <c>CRAbsorbEffectComponent</c>. The component's added-effect routine (build 26320967:
/// 0x1450BE9B0, vtable +0x2D0) evaluates <c>AbsorbMagnitude</c> and passes these flags to <c>CrAddOnAbsorbValue</c>
/// (0x14521BE40). A flag the asset leaves out has the value the constructor stores (0x144F2EFF0: both booleans true
/// at 0x144F2F00D, <c>CasualPowerScaling</c> 0, <c>CasterStats</c>, at 0x144F2F01A).
/// </summary>
public static class AbsorbPools
{
    private const string ComponentType = "CRAbsorbEffectComponent";
    private const string MultipliersField = "UseAbsorptionMultipliers";
    private const string AscensionField = "UseAscensionScaling";
    private const string PowerScalingField = "CasualPowerScaling";
    private const string PowerScalingEnum = "ECRHealAndShieldScaling";

    private const bool DefaultMultipliers = true;
    private const bool DefaultAscension = true;
    private const string DefaultPowerScaling = "CasterStats";

    public static AbsorbPool? Of(UObject? cdo, TypeMappings mappings)
    {
        if (cdo?.Owner?.GetExports().FirstOrDefault(
                export => export.ExportType.Equals(ComponentType, StringComparison.Ordinal)) is not { } component)
        {
            return null;
        }

        var scaling = PropertyWalk.GetString(component, PowerScalingField) is { } stated
            ? EnumOrdinals.Member(mappings, PowerScalingEnum, stated)
              ?? throw new InvalidOperationException(
                  $"{cdo.Name}'s {ComponentType} sets {PowerScalingField} to '{stated}', no member of {PowerScalingEnum}.")
            : DefaultPowerScaling;

        return new AbsorbPool(
            Flag(component, MultipliersField) ?? DefaultMultipliers,
            Flag(component, AscensionField) ?? DefaultAscension,
            scaling);
    }

    private static bool? Flag(UObject component, string field) =>
        PropertyWalk.Get(component, field)?.GenericValue is bool value ? value : null;
}
