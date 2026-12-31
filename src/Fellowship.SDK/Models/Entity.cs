using System.Text.Json.Serialization;

using Fellowship.SDK.Models;

namespace Fellowship.SDK;

public sealed record Entity
{
    public string? Table { get; init; }

    public EntityType? Type { get; init; }

    public int? NetId { get; init; }
    public string? Name { get; init; }

    public string? DisplayName { get; init; }

    public string? Slot { get; init; }

    public bool? GemSlot { get; init; }

    public string? ArmorType { get; init; }

    public string? PrimaryStat { get; init; }

    public IReadOnlyList<string>? Heroes { get; init; }

    public bool? UniqueEquipped { get; init; }

    public IReadOnlyList<string>? Tags { get; init; }

    public IReadOnlyList<string>? EffectTags { get; init; }

    public IReadOnlyList<StatSlot>? Stats { get; init; }

    public string? RuleSet { get; init; }

    public string? AttunementTree { get; init; }

    public IReadOnlyList<string>? Rarities { get; init; }

    public string? Description { get; init; }

    public string? Acquire { get; init; }

    public string? TitleText { get; init; }

    public string? Lore { get; init; }

    public IReadOnlyDictionary<string, string>? DescriptionsByHero { get; init; }

    public IReadOnlyList<string>? Detail { get; init; }

    public string? Icon { get; init; }

    public IReadOnlyDictionary<string, string>? IconByRarity { get; init; }

    public IconSource? IconInheritedFrom { get; init; }

    public IconSource? NameInheritedFrom { get; init; }

    public IconSource? NamedAfter { get; init; }

    /// <summary>Abilities the presentation row lists under AdditionalGameplayAbilityAssets.</summary>
    public IReadOnlyList<IconSource>? AdditionalAbilities { get; init; }

    /// <summary>The listing ability whose SendGameplayEvent triggers this additional ability.</summary>
    public IconSource? TriggeredBy { get; init; }

    /// <summary>The listing ability whose graph triggers this additional ability through CrTriggerUtilityAbility.</summary>
    public IconSource? SubcastOf { get; init; }

    public string? Category { get; init; }

    public bool? EnabledInGame { get; init; }

    public bool? NoKnownSource { get; init; }

    public double? CastTime { get; init; }
    public double? ChannelTime { get; init; }
    public double? ChannelTick { get; init; }
    public double? Cooldown { get; init; }
    public double? Charges { get; init; }
    public IReadOnlyDictionary<string, double>? ChargesByLevelType { get; init; }
    public IReadOnlyList<TargetCountFalloffSource>? TargetCountFalloff { get; init; }
    public IReadOnlyList<StaggerDeltaSource>? StaggerDeltas { get; init; }
    public double? MaxTargets { get; init; }
    public double? Cost { get; init; }

    public string? Resource { get; init; }

    public IReadOnlyList<ResourceGain>? Generates { get; init; }

    public IReadOnlyList<Threshold>? Thresholds { get; init; }

    [JsonIgnore]
    public string? Tuning { get; init; }

    /// <summary>Rows each scalar field is set from, keyed by the field's name in the document.</summary>
    [JsonIgnore]
    public IReadOnlyDictionary<string, FieldSource>? FieldSources { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? Declares { get; init; }

    public double? Range { get; init; }
    public double? MinRange { get; init; }
    public double? Radius { get; init; }
    public double? Duration { get; init; }

    public DurationScaling? DurationScaling { get; init; }
    public double? Period { get; init; }

    public bool? CastTimeScalesWithHaste { get; init; }

    public ChannelingTaskData? ChannelingData { get; init; }

    /// <summary>The <c>CRAbilityTask_DamageModificationTask</c> calls of the ability's graph.</summary>
    public IReadOnlyList<DamageModificationTask>? DamageModificationTasks { get; init; }

    /// <summary>The <c>CurveFloat</c> assets the ability's graph evaluates with <c>GetFloatValue</c>.</summary>
    public IReadOnlyList<EvaluatedCurve>? Curves { get; init; }

    /// <summary>Asset name of the main effect's <c>EffectAppliedToTheInstigatorOfTheMainEffect</c>.</summary>
    [JsonIgnore]
    public string? InstigatorDependencyEffectName { get; init; }

    /// <summary>Asset name of the main effect's <c>EffectAppliedToTheOwnerOfTheMainEffect</c>.</summary>
    [JsonIgnore]
    public string? OwnerDependencyEffectName { get; init; }

    /// <summary>True for an effect whose native class is <c>CRGameplayEffectActorDependency</c>.</summary>
    public bool? ActorDependency { get; init; }

    /// <summary>True for an effect each asset naming its class holds in a Blueprint variable no graph names.</summary>
    public bool? Unread { get; init; }

    /// <summary>The ability's <c>AbilityTags</c>, from the nearest class of its Blueprint chain with them.</summary>
    public IReadOnlyList<string>? InheritedAbilityTags { get; init; }

    public IReadOnlyList<string>? ActivationBlockedTags { get; init; }

    /// <summary>The granted tags of the effect's <c>TargetTagsGameplayEffectComponent</c>.</summary>
    public IReadOnlyList<string>? TargetTags { get; init; }

    public IReadOnlyList<string>? Executions { get; init; }

    public string? TargetAcquisition { get; init; }

    public TargetSelection? TargetSelection { get; init; }

    public bool? CastInterruptible { get; init; }

    public bool? ChannelInterruptible { get; init; }

    public bool? ChangeTargetOnTaunt { get; init; }

    public bool? AutoAttack { get; init; }

    public bool? Area { get; init; }

    public bool? Projectile { get; init; }

    public IReadOnlyList<string>? BlockAbilitiesWithTag { get; init; }

    public bool? ScaleTimeWithAttackSpeed { get; init; }

    public double? InterruptCooldownDuration { get; init; }

    public IReadOnlyList<EndAbilityPath>? EndAbilityPaths { get; init; }

    public string? CalculationPreset { get; init; }

    public IReadOnlyList<string>? ExpertiseScaling { get; init; }

    public double? GlobalCooldown { get; init; }

    public bool? GlobalCooldownScalesWithHaste { get; init; }

    public IReadOnlyList<string>? CooldownDurationScalesOff { get; init; }

    public IReadOnlyList<string>? CooldownTimeRateScalesOff { get; init; }

    public IReadOnlyList<int>? CooldownHasteGrantedBy { get; init; }

    public IReadOnlyList<int>? CooldownAccelerationGrantedBy { get; init; }

    public bool? TickrateIgnoresHaste { get; init; }

    public IReadOnlyList<CalculationModifier>? CalculationModifiers { get; init; }

    public IReadOnlyList<SetByCallerModifier>? SetByCallerModifiers { get; init; }

    public IReadOnlyList<ExecutionModifier>? ExecutionModifiers { get; init; }

    public IReadOnlyList<string>? ApplicationIgnoreTags { get; init; }

    public int? MaxStacks { get; init; }

    /// <summary>The <see cref="MaxStacks"/> of another effect, where a description value is for one stack of it.</summary>
    public int? CountedMaxStacks { get; init; }

    /// <summary>The most of each attribute a description value multiplies.</summary>
    public IReadOnlyList<AttributeCap>? AttributeCaps { get; init; }

    /// <summary>The effect's <c>StackingType</c>, for a member other than <c>None</c>.</summary>
    public string? StackingType { get; init; }

    /// <summary>The <c>StackDurationRefreshPolicy</c> of an effect with a <see cref="StackingType"/>.</summary>
    public string? StackDurationRefreshPolicy { get; init; }

    /// <summary>The <c>StackPeriodResetPolicy</c> of an effect with a <see cref="StackingType"/>.</summary>
    public string? StackPeriodResetPolicy { get; init; }

    /// <summary>The <c>StackExpirationPolicy</c> of an effect with a <see cref="StackingType"/>.</summary>
    public string? StackExpirationPolicy { get; init; }

    /// <summary>True for <c>bDenyOverflowApplication</c> on an effect with a <see cref="StackingType"/>.</summary>
    public bool? DenyOverflowApplication { get; init; }

    /// <summary>True for <c>bClearStackOnOverflow</c> on an effect with a <see cref="StackingType"/>.</summary>
    public bool? ClearStackOnOverflow { get; init; }

    /// <summary>Asset name of each of the effect's <c>OverflowEffects</c>.</summary>
    [JsonIgnore]
    public IReadOnlyList<string>? OverflowEffectNames { get; init; }

    /// <summary>True for an effect with <c>bSilentStack</c>.</summary>
    public bool? SilentStack { get; init; }

    /// <summary>True for an effect with <c>RecaptureSourceAttributesBeforeEveryExecution</c>.</summary>
    public bool? RecaptureSourceAttributesBeforeEveryExecution { get; init; }

    public int? Ticks { get; init; }

    public IReadOnlyList<SetByCallerScaling>? SetByCallerScaling { get; init; }

    public IReadOnlyList<ProcRoll>? ProcRolls { get; init; }

    public bool? Infinite { get; init; }

    public string? DurationPolicy { get; init; }

    /// <summary>
    /// The <c>EMaxHealthModificationHealthPatchPolicy</c> member the effect's <c>CRAttributeModComponent</c> states for
    /// Health when the effect changes MaxHealth.
    /// </summary>
    public string? MaxHealthModificationPolicy { get; init; }

    /// <summary>
    /// The <c>EMaxHealthModificationHealthReductionPolicy</c> member the effect's <c>CRAttributeModComponent</c> states
    /// for Health when the effect's removal lowers MaxHealth.
    /// </summary>
    public string? MaxHealthOnRemovedPolicy { get; init; }

    public IReadOnlyList<string>? ScalesOff { get; init; }

    public IReadOnlyDictionary<string, Placeholder>? Placeholders { get; init; }

    public IReadOnlyDictionary<string, object?>? Constants { get; init; }

    public IReadOnlyDictionary<string, IReadOnlyList<double?>>? ConstantsByRank { get; init; }

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>>? Talents { get; init; }

    public IReadOnlyDictionary<string, string>? TalentGates { get; init; }

    public IReadOnlyList<string>? GrantedTags { get; init; }

    public IReadOnlyDictionary<string, double>? Rows { get; init; }

    public IReadOnlyDictionary<string, double>? TagRows { get; init; }

    public IReadOnlyDictionary<string, double>? NamespaceRows { get; init; }

    public IReadOnlyDictionary<string, IReadOnlyList<string>>? GatedAdds { get; init; }

    /// <summary>Effects the entity's graph applies only behind a test of a talent tag, keyed by that tag.</summary>
    [JsonIgnore]
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? GatedEffects { get; init; }

    /// <summary>Effects the entity's properties and graph reference, by asset name.</summary>
    [JsonIgnore]
    public IReadOnlyList<string>? ReachedEffects { get; init; }

    public IReadOnlyList<string>? TestedTags { get; init; }

    public IReadOnlyList<string>? AddedTags { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? HeldTags { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? EffectAssetTags { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? AbilityTags { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? GrantedEffects { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? OngoingTags { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? CooldownTags { get; init; }

    [JsonIgnore]
    public bool? Uncooked { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? TriggerTags { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? SentEvents { get; init; }

    /// <summary>Tags of the gameplay events the ability's graph waits for through WaitGameplayEvent.</summary>
    [JsonIgnore]
    public IReadOnlyList<string>? WaitedEvents { get; init; }

    /// <summary>Asset names of the utility abilities the ability's graph triggers through CrTriggerUtilityAbility.</summary>
    [JsonIgnore]
    public IReadOnlyList<string>? UtilityAbilities { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? SpawnedActors { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? BypassCostTags { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? InstantTags { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? LooseTags { get; init; }

    [JsonIgnore]
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? ProcEffects { get; init; }

    [JsonIgnore]
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? ProcAssetTags { get; init; }

    [JsonIgnore]
    public IReadOnlyList<StackGrant>? StackGrants { get; init; }

    [JsonIgnore]
    public IReadOnlyList<CooldownTerm>? CooldownTerms { get; init; }

    [JsonIgnore]
    public IReadOnlyList<TimeRateModifier>? TimeRates { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? DurationGates { get; init; }

    /// <summary>The duration a custom duration calculation answers with each tag of its source that changes it.</summary>
    public IReadOnlyDictionary<string, double>? DurationsByTag { get; init; }

    [JsonIgnore]
    public IReadOnlyDictionary<string, CountRead>? Counts { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? GrantedAbilityNames { get; init; }

    /// <summary>Asset name of the Blueprint class the entity's class derives from, where that class is a Blueprint.</summary>
    [JsonIgnore]
    public string? ParentClassName { get; init; }

    /// <summary>Effect classes the entity's cost, cooldown and charge properties hold, by asset name.</summary>
    [JsonIgnore]
    public IReadOnlyList<string>? TimingEffects { get; init; }



    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>? GatedConstants { get; init; }

    public IReadOnlyDictionary<string, IReadOnlyList<EffectModifier>>? GatedModifiers { get; init; }

    [JsonIgnore]
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? RowUses { get; init; }

    [JsonIgnore]
    public IReadOnlyList<ForeignRead>? ForeignReads { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? OwnRows { get; init; }

    [JsonIgnore]
    public IReadOnlyList<string>? Replacements { get; init; }

    public string? TalentSlot { get; init; }

    public int? TalentSlotId { get; init; }

    public int? TalentRow { get; init; }

    public int? TalentColumn { get; init; }

    public int? TalentCost { get; init; }

    public int? Augmentation { get; init; }

    public string? GemAttribute { get; init; }

    public GemOverflow? GemOverflow { get; init; }

    public string? GemType { get; init; }

    public int? GemTier { get; init; }

    public int? GemPower { get; init; }

    public string? Rarity { get; init; }

    public int? RarityTier { get; init; }

    public int? GemNode { get; init; }

    public int? RequiredGemPower { get; init; }

    public int? Replaces { get; init; }

    public string? AugmentationCategoryTag { get; init; }

    public string? AugmentationCategory { get; init; }

    public int? MaxRank { get; init; }

    public int? AbilityMaxRank { get; init; }

    public IReadOnlyList<string>? PoolSlots { get; init; }

    public int? AbilityRank { get; init; }

    public string? IconHovered { get; init; }

    public IReadOnlyDictionary<string, string>? NameByPrimaryStat { get; init; }

    public IReadOnlyList<EnchantStat>? EnchantStats { get; init; }

    public int? RandomChance { get; init; }

    public IReadOnlyList<RankRun>? RankRuns { get; init; }

    public Entity? Grants { get; init; }

    public IReadOnlyList<Entity>? LegendaryStats { get; init; }

    public IReadOnlyList<LegendaryStatText>? UntaggedLegendaryStats { get; init; }

    public int? GrantsId { get; init; }

    public IReadOnlyList<int>? LegendaryStatIds { get; init; }

    public bool? SlotBorneTalent { get; init; }

    public IReadOnlyList<ItemSource>? Sources { get; init; }

    public int? ItemLevel { get; init; }

    public IReadOnlyList<string>? OwningHeroes { get; init; }

    public IconSource? Owner { get; init; }

    public IconSource? AppliedBy { get; init; }

    /// <summary>The effect's <c>VisualDisplayName</c>, a member of <c>CRGameplayEffectDamage</c>.</summary>
    public string? VisualDisplayName { get; init; }

    /// <summary>The effect's <c>AlwaysUseVisualDisplayName</c>, a member of <c>CRGameplayEffectDamage</c>.</summary>
    public bool? AlwaysUseVisualDisplayName { get; init; }

    /// <summary>Member of <c>CRCombatLogAbilityEffectData</c> the effect's own members give a hit's combat log id from.</summary>
    public string? LogIdClass { get; init; }

    /// <summary>The effect or ability with the id of a hit's combat log line.</summary>
    public IconSource? LoggedUnder { get; init; }

    /// <summary>True for an effect whose application, refresh, stack change and removal each write a combat log line.</summary>
    public bool? LogsEffectEvents { get; init; }

    /// <summary>The pool flags of the effect's <c>CRAbsorbEffectComponent</c>.</summary>
    public AbsorbPool? AbsorbPool { get; init; }

    /// <summary>The ability's <c>LogAsADifferentAbility</c>.</summary>
    public IconSource? LogAsADifferentAbility { get; init; }

    public IReadOnlyList<LinkedEffectSource>? LinkedBy { get; init; }

    public IReadOnlyList<CommitTriggerSource>? CommitTriggers { get; init; }

    public IReadOnlyList<IconSource>? Granted { get; init; }

    public IReadOnlyList<string>? ApplierTags { get; init; }

    public CreatureRank? Rank { get; init; }

    public double? Health { get; init; }

    public double? Armor { get; init; }

    public double? Resist { get; init; }

    public int? KillScore { get; init; }

    public int? SpiritPoints { get; init; }

    public bool? CountsTowardScore { get; init; }

    public double? Intellect { get; init; }

    public double? Strength { get; init; }

    public double? Agility { get; init; }

    public double? CritChance { get; init; }

    public double? CritMultiplier { get; init; }

    /// <summary>A creature's base <c>Haste</c>.</summary>
    public double? Haste { get; init; }

    /// <summary>A creature's base <c>AttackSpeed</c>.</summary>
    public double? AttackSpeed { get; init; }

    public IReadOnlyList<AbilityCoefficient>? Coefficients { get; init; }

    public IReadOnlyList<EffectModifier>? Modifiers { get; init; }

    public IReadOnlyList<PhaseAbility>? Abilities { get; init; }

    public IReadOnlyList<PhaseAbility>? Passives { get; init; }

    public IReadOnlyList<CreaturePhase>? Phases { get; init; }

    public IReadOnlyList<IconSource>? FoundIn { get; init; }

    public string? Background { get; init; }

    public int? MaxPlayers { get; init; }

    public double? QualifierTime { get; init; }

    public int? RequiredScore { get; init; }

    public int? MinimumHeroRank { get; init; }

    public string? LevelType { get; init; }

    public bool? SeasonalPinnacle { get; init; }

    public bool? AvailableForCasual { get; init; }

    public IReadOnlyList<int>? Difficulties { get; init; }

    public IReadOnlyList<EternalDungeon>? EternalDungeons { get; init; }

    public IReadOnlyList<LeagueDifficulties>? LeagueDifficulties { get; init; }

    public IReadOnlyList<DungeonFloor>? Floors { get; init; }

    public IReadOnlyList<PlacedCreature>? Placements { get; init; }

    public IReadOnlyList<IReadOnlyList<WorldPoint>>? Patrols { get; init; }

    public string? HeroTitle { get; init; }

    public string? HeroColor { get; init; }

    public string? Biography { get; init; }

    public string? Playstyle { get; init; }

    public string? SpiritAbility { get; init; }

    public IReadOnlyList<IconSource>? SpiritAbilityReferences { get; init; }

    public string? Role { get; init; }

    public string? RoleIcon { get; init; }

    public int? RoleOrdinal { get; init; }

    public int? OverallDifficulty { get; init; }

    public int? OverallDifficultyStars { get; init; }

    public double? Offense { get; init; }

    public double? Defense { get; init; }

    public double? Control { get; init; }

    public IReadOnlyDictionary<string, double>? BaseAttributes { get; init; }

    [JsonIgnore]
    public IReadOnlyList<Variant>? Variants { get; init; }
}

public sealed record IconSource(string Table, int NetId, string Name);

public sealed record PhaseAbility(IconSource Ability, string Phase, bool Shown)
{
    public int? Priority { get; init; }

    public string? Activation { get; init; }

    public double? DifficultyUnlocked { get; init; }

    public string? RequiredPinnacleTier { get; init; }

    public bool? Interruptible { get; init; }

    public string? ActivationTag { get; init; }

    public bool? EnabledByDefault { get; init; }

    public bool? PreserveCooldownBetweenPhases { get; init; }

    public PhaseCooldown? InitialCooldown { get; init; }

    public PhaseCooldown? Cooldown { get; init; }

    public PhaseCooldown? InterruptCooldown { get; init; }

    public PhaseCooldown? CCCooldown { get; init; }

    public PhaseCooldown? PostAbilityPadding { get; init; }
}

public sealed record GemOverflow(string Description)
{
    public IReadOnlyDictionary<string, Placeholder>? Placeholders { get; init; }

    public string? Icon { get; init; }
}

public sealed record RankRun(string Literal, IReadOnlyList<string> Printed)
{
    public IReadOnlyList<double?>? Values { get; init; }

    public string? Key { get; init; }

    public string? Transform { get; init; }

    public int? Ticks { get; init; }

    public bool? Disagrees { get; init; }
}

public sealed record Variant(string Hero)
{
    public string? HeroName { get; init; }
    public string? DisplayName { get; set; }
    public Entity? Grants { get; set; }
    public int? GrantsId { get; set; }
}

public sealed record Placeholder
{
    public string? Key { get; init; }

    public string? Attribute { get; init; }

    public double? Coefficient { get; init; }

    public double? Spread { get; init; }

    public double? Value { get; init; }

    public IReadOnlyDictionary<string, double>? ValueByHero { get; init; }

    public IReadOnlyList<double>? Ranks { get; init; }

    public bool? PerRank { get; init; }

    public string? Text { get; init; }

    public bool? Percent { get; init; }

    public bool? Multiplies { get; init; }

    public string? Format { get; init; }

    public string? ModDescriptor { get; init; }

    public string? Unit { get; init; }

    public bool? ShowDamageType { get; init; }

    public IReadOnlyList<string>? ScalesOff { get; init; }

    public IReadOnlyDictionary<string, object?>? Constants { get; init; }

    public bool? FromOwnConstants { get; init; }

    public bool? Tickrate { get; init; }

    public bool? IgnoresHaste { get; init; }

    public bool? ScalesWithExpertise { get; init; }

    public PlaceholderBracket? Bracket { get; init; }

    [JsonIgnore]
    public TokenQuantity Quantity { get; init; }

    [JsonIgnore]
    public double? PresetSpread { get; init; }

    [JsonIgnore]
    public bool PresetSpreadOverridden { get; init; }

    [JsonIgnore]
    public int? DynamicTextFloatIdentifier { get; init; }

    /// <summary>
    /// The ability whose <c>ResolveDynamicTextFloat</c> answers this token, where the token names an ability other
    /// than the one owning it.
    /// </summary>
    [JsonIgnore]
    public string? DynamicTextAbility { get; init; }

    [JsonIgnore]
    public bool FromTable { get; init; }

    [JsonIgnore]
    public bool FromCalculationClass { get; init; }

    [JsonIgnore]
    public DynamicTextToken? Token { get; init; }

    /// <summary>The other effect's stack, where the value is for one stack of it.</summary>
    [JsonIgnore]
    public CountedStack? CountedStack { get; init; }

    /// <summary>The most of an attribute the value multiplies.</summary>
    [JsonIgnore]
    public AttributeCap? AttributeCap { get; init; }
}

/// <summary>
/// An active effect with a stack count a Blueprint reads: one with the asset tag, or the one granting the ability.
/// </summary>
public sealed record CountedStack(string? AssetTag, string? GrantedAbility);

public sealed record DynamicTextToken(string Type)
{
    public string? Calculation { get; init; }

    public string? Attribute { get; init; }

    public string? Object { get; init; }

    public string? CalculationClass { get; init; }

    public string? SourceFunction { get; init; }

    public string? TableRow { get; init; }

    public string? MagnitudeRow { get; init; }

    public bool InvertValue { get; init; }

    public bool ShowModDescriptor { get; init; }

    public bool ShowAllLevels { get; init; }
}

public sealed record ForeignRead(string Tag, string Owner, string Property);

public sealed record CooldownTerm(string Array, double Value)
{
    public string? Tag { get; init; }
}

/// <summary>
/// A TimeRate attribute mod on a gameplay effect. <see cref="Value"/> adds to the rate of every timer under
/// <see cref="Tag"/>, so 1.6 runs a cooldown under the tag 2.6 times as fast.
/// </summary>
public sealed record TimeRateModifier(string Tag, double Value);

public sealed record PlaceholderTerm(string Attribute, double Coefficient);

public sealed record PlaceholderBracket(IReadOnlyList<PlaceholderTerm> Terms, double Addend);

public static class SlotKinds
{
    public const string Primary = "primary";

    public const string Fixed = "fixed";

    public const string Random = "random";
}

public sealed record StatSlot(string Stat, int Weight)
{
    public required string Kind { get; init; }
}

public enum TokenQuantity
{
    Unknown,

    Period,

    Duration,

    ExecutionMagnitude,
}

public sealed record TargetCountFalloffSource(IconSource? Effect, double Threshold, string? Row);