using CUE4Parse.MappingsProvider;
using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;

using Fellowship.SDK.Models;

namespace FellowshipExtractor.Extraction;

/// <summary>One entry of a <c>CRLinkedEffectComponent</c>: the parent applies the child when the tags allow it.</summary>
public sealed record LinkedEffect(
    string Parent,
    string Child,
    string ApplyTo,
    IReadOnlyList<string> RequiredSourceTags,
    IReadOnlyList<string> RequiredTargetTags,
    IReadOnlyList<string> BannedSourceTags)
{
    /// <summary>The component's removal and stack flags, the same for every entry of the component.</summary>
    public LinkedEffectFlags Flags { get; init; } = LinkedEffects.DefaultFlags;
}

/// <summary>
/// Reads <c>CRLinkedEffectComponent.AdditionalEffectsToApply</c> on a gameplay effect's package. A flag the component
/// leaves out has the value the constructor stores (build 26320967: 0x145030020, <c>mov dword ptr [rbx+28h],101h</c> at
/// 0x14503003D, so the two removal flags true and the two stack flags false). The component applies its entries once,
/// when its parent becomes a new active effect (<c>OnActiveGameplayEffectAdded</c> 0x1450BEF10), and its removal handler
/// 0x1450BF520 removes every effect of the component under the removal flags.
/// </summary>
public static class LinkedEffects
{
    public static readonly LinkedEffectFlags DefaultFlags = new(
        ShouldChildrenRemoveLinkedOnDestroy: true,
        ShouldParentRemoveLinkedOnDestroy: true,
        ShouldChildrenUpdateLinkedStackCount: false,
        ShouldParentUpdateLinkedStackCount: false);

    private const string Component = "CRLinkedEffectComponent";
    private const string EntriesField = "AdditionalEffectsToApply";
    private const string ChildrenRemoveField = "ShouldChildrenRemoveLinkedOnDestroy";
    private const string ParentRemoveField = "ShouldParentRemoveLinkedOnDestroy";
    private const string ChildrenStackField = "ShouldChildrenUpdateLinkedStackCount";
    private const string ParentStackField = "ShouldParentUpdateLinkedStackCount";
    private const string EffectClassField = "EffectClass";
    private const string ApplyToField = "ApplyTo";
    private const string RequiredSourceTagsField = "RequiredSourceTags";
    private const string RequiredTargetTagsField = "RequiredTargetTags";
    private const string BannedSourceTagsField = "BannedSourceTags";
    private const string CaptureSourceEnum = "EGameplayEffectAttributeCaptureSource";
    private const string DefaultReceiver = "Source";

    public static IEnumerable<LinkedEffect> Of(IPackage package, string parent, TypeMappings mappings)
    {
        foreach (var export in package.GetExports())
        {
            if (export.ExportType != Component) continue;
            if (PropertyWalk.Get(export, EntriesField)?.GenericValue is not UScriptArray entries) continue;

            var flags = new LinkedEffectFlags(
                Flag(export, ChildrenRemoveField) ?? DefaultFlags.ShouldChildrenRemoveLinkedOnDestroy,
                Flag(export, ParentRemoveField) ?? DefaultFlags.ShouldParentRemoveLinkedOnDestroy,
                Flag(export, ChildrenStackField) ?? DefaultFlags.ShouldChildrenUpdateLinkedStackCount,
                Flag(export, ParentStackField) ?? DefaultFlags.ShouldParentUpdateLinkedStackCount);

            foreach (var entry in entries.Properties)
            {
                if (entry?.GenericValue is not FScriptStruct { StructType: IPropertyHolder link }) continue;
                if (PropertyWalk.GetString(link, EffectClassField) is not { } path) continue;

                var receiver = EnumOrdinals.Member(mappings, CaptureSourceEnum, PropertyWalk.GetString(link, ApplyToField));

                yield return new LinkedEffect(
                    parent,
                    Leaf(path),
                    receiver ?? DefaultReceiver,
                    PropertyWalk.GetTags(link, RequiredSourceTagsField) ?? [],
                    PropertyWalk.GetTags(link, RequiredTargetTagsField) ?? [],
                    PropertyWalk.GetTags(link, BannedSourceTagsField) ?? [])
                {
                    Flags = flags,
                };
            }
        }
    }

    private static bool? Flag(UObject component, string field) =>
        PropertyWalk.Get(component, field)?.GenericValue is bool value ? value : null;

    private static string Leaf(string path)
    {
        var name = AbilityPresentationIndex.AssetName(path);

        return name.EndsWith("_C", StringComparison.Ordinal) ? name[..^2] : name;
    }
}
