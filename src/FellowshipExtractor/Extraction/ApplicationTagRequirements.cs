using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.UObject;

namespace FellowshipExtractor.Extraction;

/// <summary>
/// The <c>ApplicationTagRequirements.IgnoreTags</c> of a gameplay effect's
/// <c>TargetTagRequirementsGameplayEffectComponent</c>. The component's application check returns false for a target
/// with any of them (shipping exe 27468066, 0x144A426CF). <c>UGameplayEffect::ApplicationTagRequirements</c> is the
/// engine's deprecated field: the constructor and the destructor alone touch it, so it is unread here.
/// </summary>
public static class ApplicationTagRequirements
{
    private const string Component = "TargetTagRequirementsGameplayEffectComponent";
    private const string ComponentsField = "GEComponents";
    private const string RequirementsField = "ApplicationTagRequirements";
    private const string IgnoreTagsField = "IgnoreTags";
    private const string Dead = "CharacterContext.Dead";
    private const string Immobilized = "CharacterStatus.Immobilized";

    /// <summary>
    /// The tag each native effect class's constructor adds to the component's application <c>IgnoreTags</c> (+0x48).
    /// Shipping exe 27468066. The component's class getter 0x14496E690 has four callers among the constructors, one
    /// for each class below, so every other native class has no such component.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string[]> ConstructorTags = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["CRKnockbackEffect"] = [Immobilized],            // 0x14509BB67, constructor 0x14509B950
        ["CRProcEffect"] = [Dead],                        // 0x14509C55F, constructor 0x14509C390
        ["CRSetByCallerDamageGameplayEffect"] = [Dead],   // 0x14509CCF9, constructor 0x14509CAD0
        ["CRSetByCallerHealGameplayEffect"] = [Dead],     // 0x14509D0D9, constructor 0x14509CEB0
    };

    /// <summary>
    /// The tags of the nearest class of the effect's chain stating them, or those of its native class. The cooked
    /// component omits a member equal to that of the parent class's component of the same name, and an empty
    /// container is an override. A class with a <c>GEComponents</c> list and no such component in it has none, and
    /// neither has a component the parent class lacks.
    /// </summary>
    public static IReadOnlyList<string> IgnoreTags(UObject effect, AbstractFileProvider provider)
    {
        string? name = null;

        foreach (var holder in ClassDefaults.Chain(effect, provider))
        {
            var component = (holder.Owner?.GetExports() ?? []).FirstOrDefault(export => export.ExportType == Component);

            if (PropertyWalk.Get(holder, ComponentsField)?.GenericValue is UScriptArray listed &&
                !listed.Properties.Any(element =>
                    (element?.GenericValue as FPackageIndex)?.ResolvedObject?.Name.Text is { } named && named == component?.Name))
            {
                return [];
            }

            if (component is null) continue;
            if (name is not null && component.Name != name) return [];

            if (PropertyWalk.GetStruct(component, RequirementsField) is { } requirements &&
                PropertyWalk.GetTags(requirements, IgnoreTagsField) is { } tags)
            {
                return tags;
            }

            name = component.Name;
        }

        if (name is not null and not Component) return [];

        var native = ClassDefaults.NativeParent(effect, provider);

        return native is not null && ConstructorTags.TryGetValue(native[(native.LastIndexOf('.') + 1)..], out var added) ? added : [];
    }
}
