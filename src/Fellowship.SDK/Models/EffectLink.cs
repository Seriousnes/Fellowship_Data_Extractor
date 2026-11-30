namespace Fellowship.SDK.Models;

/// <summary>
/// An effect applying this one through its <c>CRLinkedEffectComponent</c>. Solar Shield applies Invictus's buffs to the
/// caster and the target while the caster holds the talent's tag.
/// </summary>
/// <param name="Parent">The effect applying this one.</param>
/// <param name="ApplyTo"><c>Source</c> for the parent's caster, <c>Target</c> for the parent's target.</param>
public sealed record EffectLink(EntityReference Parent, string ApplyTo)
{
    /// <summary>The talent or legendary power granting the tag the caster needs. A link with none is unconditional.</summary>
    public EntityReference? Talent { get; init; }

    /// <summary>The tags the caster needs. On a document the talent holding them is <see cref="Talent"/>.</summary>
    public IReadOnlyList<string>? RequiredSourceTags { get; init; }

    /// <summary>The tags the target needs.</summary>
    public IReadOnlyList<string>? RequiredTargetTags { get; init; }

    /// <summary>The tags on the caster that stop the application.</summary>
    public IReadOnlyList<string>? BannedSourceTags { get; init; }

    /// <summary>The parent component's removal and stack flags.</summary>
    public LinkedEffectFlags? Flags { get; init; }
}

/// <summary>A linked effect as the asset states it, before its references resolve.</summary>
public sealed record LinkedEffectSource(IconSource Parent, string ApplyTo)
{
    public IReadOnlyList<string>? RequiredSourceTags { get; init; }

    public IReadOnlyList<string>? RequiredTargetTags { get; init; }

    public IReadOnlyList<string>? BannedSourceTags { get; init; }

    public LinkedEffectFlags? Flags { get; init; }
}

/// <summary>
/// The removal and stack flags of a <c>CRLinkedEffectComponent</c>, each the asset's value or the constructor's
/// (build 26320967: 0x145030020). The component applies its entries once, when its parent becomes a new active effect
/// (0x1450BEF10). Its removal handler (0x1450BF520) runs on the removal of the parent and of each linked effect under the
/// removal flags, and removes every effect the component applied.
/// </summary>
public sealed record LinkedEffectFlags(
    bool ShouldChildrenRemoveLinkedOnDestroy,
    bool ShouldParentRemoveLinkedOnDestroy,
    bool ShouldChildrenUpdateLinkedStackCount,
    bool ShouldParentUpdateLinkedStackCount);
