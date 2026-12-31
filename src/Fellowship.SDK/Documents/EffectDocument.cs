using Fellowship.SDK.Models;

namespace Fellowship.SDK.Documents;

public sealed class EffectDocument : EntityDocument
{
    public string? Description { get; init; }
    public PrimaryStat? PrimaryStat { get; init; }
    public string? Icon { get; init; }

    public IReadOnlyList<string>? EffectTags { get; init; }

    /// <summary>The tags the effect's target has while the effect is active: its <c>TargetTagsGameplayEffectComponent</c>'s granted tags.</summary>
    public IReadOnlyList<string>? GrantedTags { get; init; }

    /// <summary>
    /// The <c>ApplicationTagRequirements.IgnoreTags</c> of the effect's <c>TargetTagRequirementsGameplayEffectComponent</c>,
    /// with those of its native class: an application on a target with any of them has no effect. An effect a talent
    /// grants with <c>CharacterContext.Dead</c> here is lost at a revive, because the hero is dead when the talents'
    /// effects are granted again.
    /// </summary>
    public IReadOnlyList<string>? ApplicationIgnoreTags { get; init; }

    /// <summary>The calculation class of each of the effect's <c>Executions</c>, without its package.</summary>
    public IReadOnlyList<string>? Executions { get; init; }

    public double? Duration { get; init; }

    /// <summary>The attribute the duration is a share of, where no one number states it.</summary>
    public DurationScaling? DurationScaling { get; init; }

    /// <summary>
    /// The duration the effect's custom duration calculation answers when the effect's source holds one tag the
    /// calculation tests, for each tag that changes it. <see cref="Duration"/> is the answer with none of them.
    /// </summary>
    public IReadOnlyDictionary<string, double>? DurationsByTag { get; init; }

    public double? Period { get; init; }
    public double? Cooldown { get; init; }
    public double? Range { get; init; }
    public double? Radius { get; init; }
    public double? Cost { get; init; }

    public bool? TickrateIgnoresHaste { get; init; }

    /// <summary>
    /// The stack count cap of an effect with a <see cref="StackingType"/>: its <c>StackCountMax</c>. A stacking effect
    /// with no cap has none.
    /// </summary>
    public int? MaxStacks { get; init; }

    /// <summary>
    /// The <see cref="MaxStacks"/> of another effect, where a value of this effect's description is for one stack of
    /// it. The applying ability multiplies the value by that stack count.
    /// </summary>
    public int? CountedMaxStacks { get; init; }

    /// <summary>
    /// The most of each attribute a value of the description multiplies: the constant in an <c>FMin</c> with the
    /// attribute, in the <c>ResolveDynamicTextFloat</c> of the ability with the value.
    /// </summary>
    public IReadOnlyList<AttributeCap>? AttributeCaps { get; init; }

    /// <summary>
    /// The effect's <c>StackingType</c>, a member of <c>EGameplayEffectStackingType</c> other than <c>None</c>.
    /// <c>AggregateByTarget</c>: a target has one stack of the effect. <c>AggregateBySource</c>: a target has one
    /// stack for each instigator. An application on a stack adds the applied spec's stack count up to
    /// <see cref="MaxStacks"/> and replaces the stack's spec, so the SetByCaller magnitudes and the captured source
    /// attributes of the new application are those of every stack. An effect with no <c>StackingType</c> has no
    /// stack: each application is an active effect of its own, with its own duration and ticks.
    /// </summary>
    public string? StackingType { get; init; }

    /// <summary>
    /// The <c>StackDurationRefreshPolicy</c> of an effect with a <see cref="StackingType"/>, a member of
    /// <c>EGameplayEffectStackingDurationPolicy</c>. <c>RefreshOnSuccessfulApplication</c>: an application on the
    /// stack restarts the duration. <c>NeverRefresh</c>: the duration is that of the first application.
    /// </summary>
    public string? StackDurationRefreshPolicy { get; init; }

    /// <summary>
    /// The <c>StackPeriodResetPolicy</c> of an effect with a <see cref="StackingType"/>, a member of
    /// <c>EGameplayEffectStackingPeriodPolicy</c>. <c>ResetOnSuccessfulApplication</c>: an application on the stack
    /// sets the period timer again, so the next tick is one full period after it. <c>NeverReset</c>: the running
    /// timer is kept.
    /// </summary>
    public string? StackPeriodResetPolicy { get; init; }

    /// <summary>
    /// The <c>StackExpirationPolicy</c> of an effect with a <see cref="StackingType"/>, a member of
    /// <c>EGameplayEffectStackingExpirationPolicy</c>, read at the end of the duration. <c>ClearEntireStack</c>: the
    /// effect ends. <c>RemoveSingleStackAndRefreshDuration</c>: one stack ends and the duration restarts.
    /// <c>RefreshDuration</c>: the duration restarts with every stack.
    /// </summary>
    public string? StackExpirationPolicy { get; init; }

    /// <summary>
    /// True for <c>bDenyOverflowApplication</c>: an application on a stack at <see cref="MaxStacks"/> changes nothing
    /// of the stack. Without it the application replaces the stack's spec and follows
    /// <see cref="StackDurationRefreshPolicy"/> and <see cref="StackPeriodResetPolicy"/>.
    /// </summary>
    public bool? DenyOverflowApplication { get; init; }

    /// <summary>
    /// True for <c>bClearStackOnOverflow</c>: with <see cref="DenyOverflowApplication"/>, an application on a stack at
    /// <see cref="MaxStacks"/> ends the effect.
    /// </summary>
    public bool? ClearStackOnOverflow { get; init; }

    /// <summary>The effect's <c>OverflowEffects</c>: each is applied by an application on a stack at <see cref="MaxStacks"/>.</summary>
    public IReadOnlyList<EntityReference>? OverflowEffects { get; init; }

    /// <summary>
    /// True for <c>bSilentStack</c>, a member of <c>CRGameplayEffectDamage</c>: the damage calculation has no stack
    /// count term for the effect's hit. A damage or healing execution of any other stacking effect multiplies by the
    /// stack count.
    /// </summary>
    public bool? SilentStack { get; init; }

    /// <summary>
    /// True for <c>RecaptureSourceAttributesBeforeEveryExecution</c>: each execution, a periodic tick included,
    /// captures the source's attributes again. Without it the source's attributes are those of the spec's creation,
    /// and of the latest application on a stack.
    /// </summary>
    public bool? RecaptureSourceAttributesBeforeEveryExecution { get; init; }

    /// <summary>
    /// Periodic executions over the duration: one per whole period, and one more on application unless the effect
    /// declares it does not execute then. An effect of the <c>HasDuration</c> policy alone has them.
    /// </summary>
    public int? Ticks { get; init; }

    public bool? Infinite { get; init; }

    /// <summary>
    /// The effect's <c>DurationPolicy</c>, a member of <c>EGameplayEffectDurationType</c>: <c>Instant</c>,
    /// <c>Infinite</c> or <c>HasDuration</c>. An <c>Instant</c> effect executes once for each application, so a
    /// <see cref="Duration"/> and a <see cref="Period"/> on it are rows of the ability or the actor applying it.
    /// </summary>
    public string? DurationPolicy { get; init; }

    /// <summary>
    /// The <c>EMaxHealthModificationHealthPatchPolicy</c> member the effect's <c>CRAttributeModComponent</c> states for
    /// Health when the effect changes MaxHealth. Null where the component is absent or leaves it at the class default.
    /// </summary>
    public string? MaxHealthModificationPolicy { get; init; }

    /// <summary>
    /// The <c>EMaxHealthModificationHealthReductionPolicy</c> member the effect's <c>CRAttributeModComponent</c> states
    /// for Health when the effect's removal lowers MaxHealth. Null where the component is absent or leaves it at the
    /// class default.
    /// </summary>
    public string? MaxHealthOnRemovedPolicy { get; init; }

    public IReadOnlyList<string>? ScalesOff { get; init; }
    public IReadOnlyList<Placeholder>? Placeholders { get; init; }
    public IReadOnlyList<string>? Schools { get; init; }

    public IReadOnlyList<EffectModifier>? Modifiers { get; init; }

    /// <summary>Attribute-based modifiers its executions apply to the attributes they capture.</summary>
    public IReadOnlyList<CalculationModifier>? CalculationModifiers { get; init; }

    /// <summary>Modifiers its executions apply with a magnitude the applier sets on the spec.</summary>
    public IReadOnlyList<SetByCallerModifier>? SetByCallerModifiers { get; init; }

    /// <summary>Modifiers its executions apply with a fixed magnitude or one a magnitude calculation class answers.</summary>
    public IReadOnlyList<ExecutionModifier>? ExecutionModifiers { get; init; }

    /// <summary>
    /// The row of <c>DT_EffectCalculationPresets</c> the effect's <c>EffectCalculationPreset</c> names, on an effect
    /// with a damage or healing execution. <c>settings.json</c>'s <c>effectCalculationPresets</c> has the row.
    /// </summary>
    public string? CalculationPreset { get; init; }

    /// <summary>
    /// The quantities multiplied by the source's <c>Expertise</c>: <c>Damage</c>, <c>Healing</c> or <c>Absorb</c>.
    /// Empty on a hero's damage, healing or absorb effect with no such multiplier.
    /// </summary>
    public IReadOnlyList<string>? ExpertiseScaling { get; init; }

    public IReadOnlyList<ResourceGain>? Generates { get; init; }

    public IReadOnlyList<Threshold>? Thresholds { get; init; }

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>>? Talents { get; init; }

    public EntityReference? NameBorrowedFrom { get; init; }
    public EntityReference? TextureBorrowedFrom { get; init; }

    public IReadOnlyList<Hero>? Heroes { get; init; }

    public EntityReference? Owner { get; init; }

    public EntityReference? AppliedBy { get; init; }

    /// <summary>
    /// The effect's <c>VisualDisplayName</c>, a member of <c>CRGameplayEffectDamage</c>: the name of a combat log line
    /// with the effect's id, on an effect with no <c>GameplayEffectUIData_BuffDebuff</c> name.
    /// </summary>
    public string? VisualDisplayName { get; init; }

    /// <summary>
    /// The effect's <c>AlwaysUseVisualDisplayName</c>, a member of <c>CRGameplayEffectDamage</c>. With a
    /// <see cref="VisualDisplayName"/> it gives the effect's hit a combat log line of its own id and name.
    /// </summary>
    public bool? AlwaysUseVisualDisplayName { get; init; }

    /// <summary>
    /// The member of <c>CRCombatLogAbilityEffectData</c> with the id of the combat log line of the effect's hit, on an
    /// effect with a damage or healing execution. <c>EffectClass</c>: the line has the effect's id. The effect derives
    /// from <c>CRGameplayEffectDamage</c> and has a <see cref="DurationPolicy"/> other than <c>Instant</c>, or has
    /// <see cref="AlwaysUseVisualDisplayName"/> with a <see cref="VisualDisplayName"/>. <c>AbilityClass</c>: the line
    /// has the id of the hit's instigating ability, or of that ability's <c>logAsADifferentAbility</c>. Where the
    /// ability has no <c>CRAbilityDataRow</c> name, or the hit has no ability, the line has the effect's id. An
    /// <see cref="AlwaysUseVisualDisplayName"/> effect of an auto attack ability is logged as <c>AbilityClass</c>.
    /// </summary>
    public string? LogIdClass { get; init; }

    /// <summary>
    /// The effect or ability with the id of the combat log line of the effect's hit, with the ability in
    /// <see cref="AppliedBy"/> as the hit's instigating ability. Where <see cref="AppliedBy"/> is an effect, the
    /// instigating ability is the ability applying that effect. Null for a <see cref="LogIdClass"/> of
    /// <c>AbilityClass</c> with no applying ability.
    /// </summary>
    public EntityReference? LoggedUnder { get; init; }

    /// <summary>
    /// True for an effect whose application, refresh, stack change and removal each write a combat log line
    /// (<c>EFFECT_APPLIED</c>, <c>EFFECT_REFRESHED</c>, <c>EFFECT_REMOVED</c>), each with the effect's id. The effect
    /// has a <see cref="DurationPolicy"/> other than <c>Instant</c>, an asset tag among <c>Effect.Buff</c>,
    /// <c>Effect.Debuff</c>, <c>EffectVisualization.Icon</c> and <c>EffectVisualization.IconOnPartyUnitFrame</c>, and
    /// a <c>GameplayEffectUIData_BuffDebuff</c> or <see cref="AlwaysUseVisualDisplayName"/> with a
    /// <see cref="VisualDisplayName"/>. An effect with a duration and no such lines is active with no line in the log.
    /// </summary>
    public bool? LogsEffectEvents { get; init; }

    /// <summary>
    /// The pool flags of the effect's <c>CRAbsorbEffectComponent</c>, for an effect with one. When the effect becomes
    /// active its pool is <c>AbsorbMagnitude</c> times the factors these flags select; settings.json
    /// <c>damageAbsorption.poolText</c> has the rule.
    /// </summary>
    public AbsorbPool? AbsorbPool { get; init; }

    /// <summary>Effects applying this one through a linked effect component.</summary>
    public IReadOnlyList<EffectLink>? LinkedBy { get; init; }

    /// <summary>The commit waits applying the effect.</summary>
    public IReadOnlyList<CommitTrigger>? AppliedOnCommitOf { get; init; }

    public EntityReference? PartOf { get; init; }

    /// <summary>The effect whose Blueprint class this effect's class derives from.</summary>
    public EntityReference? ParentClass { get; init; }

    /// <summary>
    /// The <c>EffectAppliedToTheInstigatorOfTheMainEffect</c> of this effect's <c>CRActorDependencyComponent</c>.
    /// This effect's instigator has it for one hit alone: a hit on the instigator whose source has this effect. It is
    /// applied before the hit's attribute gather with this effect's stack count and removed after the hit. A hit
    /// with the outcome <c>Miss</c>, <c>Parry</c> or <c>Dodge</c> has no removal, and the effect then stays until the
    /// next hit of that source with any other outcome, or until this effect ends.
    /// </summary>
    public EntityReference? EffectAppliedToTheInstigatorOfTheMainEffect { get; init; }

    /// <summary>
    /// The <c>EffectAppliedToTheOwnerOfTheMainEffect</c> of this effect's <c>CRActorDependencyComponent</c>. This
    /// effect's owner has it for one hit alone: a hit on the owner whose source is this effect's instigator. The
    /// application and the removal are those of <see cref="EffectAppliedToTheInstigatorOfTheMainEffect"/>.
    /// </summary>
    public EntityReference? EffectAppliedToTheOwnerOfTheMainEffect { get; init; }

    /// <summary>
    /// True for an effect whose native class is <c>CRGameplayEffectActorDependency</c>, the class of an effect a
    /// <c>CRActorDependencyComponent</c> names. Its own duration has no part: the main effect's hits apply and remove it.
    /// </summary>
    public bool? ActorDependency { get; init; }

    /// <summary>
    /// True for an effect each asset naming its class holds in a Blueprint variable no graph names. Nothing in the
    /// build applies the effect, so its modifiers change no attribute.
    /// </summary>
    public bool? Unread { get; init; }

    /// <summary>Effects the effect's properties and graph reference.</summary>
    public IReadOnlyList<EntityReference>? Applies { get; init; }

    /// <summary>Effects applied by or part of the same ability as this one.</summary>
    public IReadOnlyList<EntityReference>? Siblings { get; init; }

    /// <summary>Abilities the effect grants.</summary>
    public IReadOnlyList<EntityReference>? Grants { get; init; }

    public IReadOnlyList<EntityReference>? Origins { get; init; }

    public string? Role { get; init; }

    public IReadOnlyList<EntityReference>? ChangedBy { get; init; }

    public IReadOnlyList<Change>? Changes { get; init; }
}
