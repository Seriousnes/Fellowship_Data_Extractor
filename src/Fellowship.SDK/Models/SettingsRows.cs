namespace Fellowship.SDK;

public sealed record HeroEntry(string Name, string? ArmorType, string PrimaryStat)
{
    public string? Color { get; init; }

    public string? Portrait { get; init; }
}

public sealed record RarityEntry(int Tier, string Name, string DisplayName, string GemDisplayName);

public sealed record AbilityCategoryEntry(string Name, int Value);

public sealed record TemperCeiling(int ItemLevel, int MaxTempers);

public sealed record DropItemLevel(string Row, int Difficulty, int ItemLevel);

public sealed record GlyphEntry(string Name, string Augmentation, string TierLevel, string TierSources, int Tiers);

public sealed record AttunementTreeEntry(string Tag)
{
    public bool UseRecipeRowUnlocks { get; init; }

    public int? RowsUnlockedAtItemGeneration { get; init; }

    public IReadOnlyDictionary<int, int> RowToUpgradeRequirement { get; init; } = new Dictionary<int, int>();

    public IReadOnlyList<AttunementTreeNode> Nodes { get; init; } = [];

    public AttunementTreeLayout? Layout { get; init; }
}

public sealed record AttunementTreePoint(double X, double Y);

public sealed record AttunementTreeLayout(string Widget, double Width, double Height)
{
    public required AttunementTreePoint Root { get; init; }

    public IReadOnlyList<AttunementTreeRootLayer> RootLayers { get; init; } = [];

    public double NodeWidth { get; init; }

    public double NodeHeight { get; init; }

    public IReadOnlyDictionary<int, AttunementTreePoint> Nodes { get; init; } = new Dictionary<int, AttunementTreePoint>();
}

public sealed record AttunementTreeRootLayer(double Width, double Height)
{
    public string? Texture { get; init; }

    public bool Item { get; init; }
}

public sealed record AttunementNodeColorRows(string Otherwise)
{
    public IReadOnlyDictionary<string, string> ByCategory { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

public sealed record AttunementTreeNode(int UITreeIndex, int AugmentationRowIndex)
{
    public IReadOnlyList<int> ParentNodes { get; init; } = [];

    public IReadOnlyList<int> ChildrenNodes { get; init; } = [];

    public IReadOnlyList<string> AugmentationCategories { get; init; } = [];

    public bool RandomizedFromAugmentationCategories { get; init; }

    public int? MinDungeonRatingAtGenerationTime { get; init; }

    public int? EnableAtItemLevel { get; init; }

    public int? MaxRankOverride { get; init; }
}

public sealed record AttunementNodeUpgradeCost(int Rank, double Cost, int Currency);

public sealed record DifficultyLevel
{
    public string Name { get; init; } = string.Empty;

    public string Label { get; init; } = string.Empty;

    public double Health { get; init; }

    public double Damage { get; init; }

    public double? MaxDungeonScore { get; init; }
}

public sealed record LeagueKindEntry(string Name, int Value);

public sealed record LeagueEntry(
    string Row,
    string Name,
    string Tag,
    [property: System.Text.Json.Serialization.JsonConverter(
        typeof(System.Text.Json.Serialization.JsonStringEnumConverter<LeagueKind>))]
    LeagueKind Kind)
{
    public int MinimumDifficulty { get; init; }

    public int MaximumDifficulty { get; init; }

    public IReadOnlyList<int> Difficulties { get; init; } = [];

    public string? GameMode { get; init; }
}

public sealed record DungeonDifficultyScaling(double HealthMultiplier, double DamageMultiplier);

public sealed record MultiTargetDamageFalloff
{
    public string Latex { get; init; } = string.Empty;

    public string DisplayText { get; init; } = string.Empty;

    public IReadOnlyList<FormulaSymbol> Symbols { get; init; } = [];
}

public sealed record FormulaSymbol(string Symbol, string Meaning);

/// <summary>
/// Every hero's <c>CRStaggerActorComponent</c>, as <c>BP_PlayerCharacter</c> binds it. The component spreads each
/// part over <see cref="Buckets"/> buckets and, every <see cref="Period"/> seconds while the pool holds Stagger, deals
/// the first bucket as <see cref="DamageEffect"/> and shifts the rest forward.
/// </summary>
public sealed record StaggerSettings
{
    /// <summary>Seconds between ticks (<c>StaggerPeriodRef</c>).</summary>
    public double Period { get; init; }

    public string PeriodRow { get; init; } = string.Empty;

    /// <summary>Bucket count, the ceiling of <c>StaggerDurationRef</c>.</summary>
    public int Buckets { get; init; }

    public string BucketsRow { get; init; } = string.Empty;

    /// <summary>Cap on the pool as a share of MaxHealth (<c>StaggerMaxHealthPercentage</c>).</summary>
    public double MaxHealthPercentage { get; init; }

    public string MaxHealthPercentageRow { get; init; } = string.Empty;

    /// <summary>Effect a tick applies to the owner.</summary>
    public string DamageEffect { get; init; } = string.Empty;

    /// <summary>SetByCaller tag holding a tick's damage.</summary>
    public string DamageSetByCallerTag { get; init; } = string.Empty;

    public string DisplayText { get; init; } = string.Empty;

    /// <summary>Attribute the cap multiplies: the owner's current value at each add.</summary>
    public string MaxHealthAttribute { get; init; } = string.Empty;

    /// <summary>Attribute of a hit's target. The pool takes the hit's Health damage times it.</summary>
    public string DamageAdditionFactorAttribute { get; init; } = string.Empty;

    /// <summary>Attribute of a heal's target. The heal removes its amount times it from the pool.</summary>
    public string HealReductionFactorAttribute { get; init; } = string.Empty;

    /// <summary>Tag of a heal effect <see cref="HealReductionFactorAttribute"/> applies to.</summary>
    public string HealAffectStaggerTag { get; init; } = string.Empty;

    /// <summary>Tags of a damage effect the pool takes no part of.</summary>
    public IReadOnlyList<string> DamageIgnoreStaggerTags { get; init; } = [];

    /// <summary>Execution adding its set-by-caller magnitude to the target's pool. A negative magnitude is a cleanse.</summary>
    public string ModifyExecution { get; init; } = string.Empty;

    /// <summary>Set-by-caller tag <see cref="ModifyExecution"/> reads.</summary>
    public string ModifySetByCallerTag { get; init; } = string.Empty;

    /// <summary>Resource type of the <c>RESOURCE_CHANGED</c> combat log line a <see cref="ModifyExecution"/> delta writes.</summary>
    public int LoggedResourceType { get; init; }

    public string CapText { get; init; } = string.Empty;

    public string RemovalText { get; init; } = string.Empty;

    public string LoggedChangeText { get; init; } = string.Empty;
}

/// <summary>
/// The respawn of a dead player in a dungeon, as <c>CRGameModeBase</c> runs it: each player revives on a respawn
/// request of their own, and a respawn applies <see cref="CooldownEffect"/>.
/// </summary>
public sealed record RespawnSettings
{
    /// <summary>The dungeon game mode's <c>RespawnCooldownEffect</c>.</summary>
    public string CooldownEffect { get; init; } = string.Empty;

    /// <summary>Seconds the effect lasts.</summary>
    public double CooldownDuration { get; init; }

    public string CooldownDurationRow { get; init; } = string.Empty;

    /// <summary>Tag the effect grants. A respawn request is refused while the character has it.</summary>
    public string CooldownTag { get; init; } = string.Empty;

    public string DisplayText { get; init; } = string.Empty;
}

/// <summary>
/// The chance <c>CRRandomStreamComponent.RollProcPerMinute</c> gives one roll at a rate, as the shipping binary
/// computes it. A proc roll's rate is its <see cref="ProcRoll.Formula"/>.
/// </summary>
public sealed record ProcPerMinuteRoll
{
    public string Latex { get; init; } = string.Empty;

    public string DisplayText { get; init; } = string.Empty;

    public IReadOnlyList<FormulaSymbol> Symbols { get; init; } = [];

    /// <summary>The attribute a hasted rate is multiplied by. It holds 1 plus the Haste percentage.</summary>
    public string HasteAttribute { get; init; } = string.Empty;

    /// <summary>Until a stream's first proc, the chance is at least the rate divided by this.</summary>
    public double FirstProcChanceFloorDivisor { get; init; }

    /// <summary>The most seconds since the last proc the drought factor counts.</summary>
    public double LongestDrought { get; init; }
}

/// <summary>
/// The split of one hit between the target's absorption effects and its Health, as the shipping binary's damage
/// calculation computes it, and the amount the combat log writes for the hit.
/// </summary>
public sealed record DamageAbsorption
{
    public string DisplayText { get; init; } = string.Empty;

    /// <summary>The amount, hit points and absorption of the hit's combat log line.</summary>
    public string LoggedAmountText { get; init; } = string.Empty;

    /// <summary>
    /// The pool of an effect with a <c>CRAbsorbEffectComponent</c> when the effect becomes active, and on an application
    /// to its stack. An effect document's <c>absorbPool</c> has the component's flags.
    /// </summary>
    public string PoolText { get; init; } = string.Empty;

    public IReadOnlyList<FormulaSymbol> Symbols { get; init; } = [];

    /// <summary>The tag of an effect the hit is split over.</summary>
    public string EffectTag { get; init; } = string.Empty;

    /// <summary>The set-by-caller magnitude with an effect's pool.</summary>
    public string PoolMagnitude { get; init; } = string.Empty;

    /// <summary>The set-by-caller magnitude with the share of absorbed damage an effect's pool loses.</summary>
    public string ConsumptionScalerMagnitude { get; init; } = string.Empty;

    /// <summary>The consumption scaler of an effect with no such magnitude.</summary>
    public double DefaultConsumptionScaler { get; init; }

    /// <summary>The factor on an effect's consumption scaler for a hit its deduction crits on.</summary>
    public double DeductionCritScaler { get; init; }

    /// <summary>The attribute of the effect's instigator the deduction crit chance comes from.</summary>
    public string CritChanceAttribute { get; init; } = string.Empty;

    /// <summary>The most times one hit goes through the effects.</summary>
    public int MostPasses { get; init; }
}

/// <summary>
/// A hero's Mana regeneration: a timer of the tick time, set again after each tick and fired on a server frame.
/// </summary>
public sealed record ManaRegeneration
{
    public string DisplayText { get; init; } = string.Empty;

    public IReadOnlyList<FormulaSymbol> Symbols { get; init; } = [];

    /// <summary>The tag choosing the in-combat attributes.</summary>
    public string InCombatTag { get; init; } = string.Empty;

    public string TickTimeAttribute { get; init; } = string.Empty;

    public string RateAttribute { get; init; } = string.Empty;

    public string OutOfCombatTickTimeAttribute { get; init; } = string.Empty;

    public string OutOfCombatRateAttribute { get; init; } = string.Empty;

    /// <summary>Server frames a second (<c>NetServerMaxTickRate</c>).</summary>
    public double ServerTickRate { get; init; }
}

/// <summary>
/// A hero's Spirit points: the grant for damage dealt by the shared hero passive, its gain calculation, and the chance
/// of a Spirit proc (<c>docs/hero-threat-targeting-spirit-and-resource-lines.md</c>).
/// </summary>
public sealed record SpiritPointSettings
{
    /// <summary>The grant for damage dealt, in words.</summary>
    public string GrantText { get; init; } = string.Empty;

    /// <summary>The chance of a Spirit proc, in words.</summary>
    public string RefundChanceText { get; init; } = string.Empty;

    public IReadOnlyList<FormulaSymbol> Symbols { get; init; } = [];

    /// <summary>The shared hero passive with the grant.</summary>
    public string GrantAbility { get; init; } = string.Empty;

    /// <summary>The share of a creature's Spirit point value a hit of its whole MaxHealth gives.</summary>
    public double DamageScaler { get; init; }

    public string DamageScalerRow { get; init; } = string.Empty;

    /// <summary>The factor of every gain after the dungeon timer has expired.</summary>
    public double TimerExpiredMultiplier { get; init; }

    public string TimerExpiredMultiplierRow { get; init; } = string.Empty;

    /// <summary>The effect every grant applies, its magnitude in <see cref="SetByCallerTag"/>.</summary>
    public string GainEffect { get; init; } = string.Empty;

    public string SetByCallerTag { get; init; } = string.Empty;
}

/// <summary>
/// The duration an effect restarts with when its stack refreshes, as the ability system component's refresh routine
/// computes it (build 26320967: 0x1452D7CD0, <c>mulss</c> 0x1452D7E11 to <c>addss</c> 0x1452D7E22).
/// </summary>
public sealed record EffectDurationRefresh
{
    public string DisplayText { get; init; } = string.Empty;

    public IReadOnlyList<FormulaSymbol> Symbols { get; init; } = [];

    /// <summary>The asset tag of an effect that keeps part of its time remaining on a refresh.</summary>
    public string CarryOverTag { get; init; } = string.Empty;

    /// <summary>The asset tag of an effect that restarts at its duration even with <see cref="CarryOverTag"/>.</summary>
    public string ExcludedTag { get; init; } = string.Empty;

    /// <summary>
    /// The most time remaining kept, as a share of the duration
    /// (<c>CRAbilitySystemGlobals.GameplayEffectRefreshDurationCarryOverLimit</c>).
    /// </summary>
    public double CarryOverLimit { get; init; }
}
