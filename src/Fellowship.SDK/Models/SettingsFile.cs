namespace Fellowship.SDK;

public sealed record StatCalculationFile
{
    public PrimaryStatPool? PrimaryPool { get; init; }
    public SecondaryStatPool? SecondaryPool { get; init; }

    public double PrimaryPowerBase { get; init; }
    public double PrimaryAndStaminaMultiplier { get; init; }

    public double StatRarityBase { get; init; }

    public SlotStatSettings BaseSlot { get; init; } = new();

    public IReadOnlyDictionary<string, SlotWeight> SlotWeights { get; init; } =
        new Dictionary<string, SlotWeight>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, ArmorTypeWeight> ArmorWeights { get; init; } =
        new Dictionary<string, ArmorTypeWeight>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, AttributeDisplay> Attributes { get; init; } =
        new Dictionary<string, AttributeDisplay>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, IReadOnlyDictionary<int, RaritySlots>> RarityAdditions { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<int, RaritySlots>>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, ItemSlotDefinition> SlotDefinitions { get; init; } =
        new Dictionary<string, ItemSlotDefinition>(StringComparer.Ordinal);
}

public sealed record SettingsFile
{
    public DateTimeOffset? BuildDate { get; init; }

    public IReadOnlyList<HeroEntry> Heroes { get; init; } = [];

    public IReadOnlyList<RarityEntry> Rarities { get; init; } = [];

    public IReadOnlyList<AbilityCategoryEntry> AbilityCategories { get; init; } = [];

    public IReadOnlyDictionary<string, string> PrintFormats { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, string> Colors { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, TextStyle> TextStyles { get; init; } =
        new Dictionary<string, TextStyle>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> GemTypes { get; init; } = [];

    public IReadOnlyDictionary<string, string> SlotIcons { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> RarityOrnaments { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<int, string> TalentTierPlates { get; init; } = new Dictionary<int, string>();

    public IReadOnlyDictionary<string, string> RarityColorRows { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> SectionHeadingRows { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, IReadOnlyList<TemperCeiling>> MaxTempers { get; init; } =
        new Dictionary<string, IReadOnlyList<TemperCeiling>>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<DropItemLevel> DropItemLevels { get; init; } = [];

    public GlyphEntry Glyphs { get; init; } = new(string.Empty, string.Empty, string.Empty, string.Empty, 0);

    public IReadOnlyDictionary<int, DifficultyLevel> DifficultyScaling { get; init; } =
        new Dictionary<int, DifficultyLevel>();

    public IReadOnlyDictionary<string, IReadOnlyDictionary<int, DungeonDifficultyScaling>> DungeonDifficultyScaling { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<int, DungeonDifficultyScaling>>(StringComparer.Ordinal);

    public int? ModifierAbilityUnlock { get; init; }

    public MultiTargetDamageFalloff MultiTargetDamageFalloff { get; init; } = new();

    public ProcPerMinuteRoll ProcPerMinuteRoll { get; init; } = new();

    public DamageAbsorption DamageAbsorption { get; init; } = new();

    public EffectDurationRefresh EffectDurationRefresh { get; init; } = new();

    /// <summary>
    /// The health fraction of each native character state (<c>CharacterContext.LowHealth</c> for <c>LowHealth</c>), from
    /// the <c>*FractionTheshold</c> keys of <c>[/Script/fellowship.CRCharacterBase]</c> in DefaultGame.ini.
    /// </summary>
    public IReadOnlyDictionary<string, double> CharacterStateHealthFractions { get; init; } =
        new Dictionary<string, double>(StringComparer.Ordinal);

    /// <summary>
    /// The test of each state in <see cref="CharacterStateHealthFractions"/>, with <c>f</c> its fraction.
    /// <c>CRCharacterBase::Tick</c> runs it once a frame and grants or removes the state's tag.
    /// </summary>
    public IReadOnlyDictionary<string, string> CharacterStateComparisons { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public ManaRegeneration ManaRegeneration { get; init; } = new();

    public StaggerSettings? Stagger { get; init; }

    public RespawnSettings? Respawn { get; init; }

    public SpiritPointSettings? SpiritPoints { get; init; }

    public IReadOnlyList<LeagueKindEntry> LeagueKinds { get; init; } = [];

    public IReadOnlyList<LeagueEntry> Leagues { get; init; } = [];

    /// <summary>The run reward table of each league kind.</summary>
    public IReadOnlyList<RunRewardEntry> RunRewards { get; init; } = [];

    public IReadOnlyList<AttunementTreeEntry> AttunementTrees { get; init; } = [];

    public IReadOnlyList<AttunementNodeUpgradeCost> AttunementNodeUpgradeCosts { get; init; } = [];

    public AttunementNodeColorRows? AttunementNodeColorRows { get; init; }

    public string? AttunementTreeHeader { get; init; }

    public AugmentationTooltipText? AugmentationTooltip { get; init; }

    public AbilityTooltipText? AbilityTooltip { get; init; }

    public IReadOnlyList<ModifierTypeEntry> ModifierTypes { get; init; } = [];

    public EmptyModifierSlot? EmptyModifierSlot { get; init; }

    public StatCalculationFile StatCalculation { get; init; } = new();

    /// <summary>Each row of <c>DT_EffectCalculationPresets</c>, by its row name.</summary>
    public IReadOnlyDictionary<string, EffectCalculationPresetEntry> EffectCalculationPresets { get; init; } =
        new Dictionary<string, EffectCalculationPresetEntry>(StringComparer.Ordinal);

    /// <summary>
    /// The <c>RelevantAttributesToCapture</c> of each native damage and healing calculation class, by the class name
    /// an effect's <c>executions</c> has.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<AttributeCapture>> RelevantAttributesToCapture { get; init; } =
        new Dictionary<string, IReadOnlyList<AttributeCapture>>(StringComparer.Ordinal);

    public ThreatSettings? Threat { get; init; }

    public AiGlobals? AiGlobals { get; init; }

    public PartyScaling? PartyScaling { get; init; }

    /// <summary>The damage and scale rows of <c>CT_DungeonModifiers</c>, by their row name.</summary>
    public IReadOnlyDictionary<string, double> DungeonModifiers { get; init; } =
        new Dictionary<string, double>(StringComparer.Ordinal);

    public ItemSettingsFile Items { get; init; } = new();
}
