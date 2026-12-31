using System.Collections.Concurrent;

using CUE4Parse.FileProvider;
using CUE4Parse.MappingsProvider;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Kismet;

using Fellowship.SDK.Models;

namespace FellowshipExtractor.Extraction;

public delegate string? IconWriter(string iconObjectPath, string? rarity);

public sealed class EntityResolver
{
    private const string MappingKeyField = "GrantedAbilityMappingKey";
    private const string RuleSetField = "RuleSet";
    private const string RuleSetPrefix = "DynamicHeroItemRuleSet.";
    private const string VisualKeyField = "VisualCollectionMappingKey";
    private const string SlotOrdinalField = "HeroItemType";
    private const string WeaponSlot = "Weapon";
    private const string ArmoredWeaponHero = "Warmaster";
    private const string DungeonLevelType = "Dungeon";
    private const string AdventureLevelType = "Adventure";
    private const string HoveredIconField = "UIIconHovered";
    private const string EffectTable = "GameplayEffect";
    private const int MaxLinkDepth = 8;
    private const string CostEffectClass = "/Script/fellowship.CRCostEffect";
    private const string AbilityTypePrefix = "AbilityType.";
    private const string TalentTagPrefix = "Talents.";
    private const string TagSuffix = "Tag";
    private const int MinimumGatePrefix = 8;
    private const string GrantedTagsField = "GrantedGameplayTags";
    private const string GrantedEffectsField = "GrantedGameplayEffects";
    private const string AbilityTagsField = "AbilityTags";
    private const string CooldownTagsField = "CooldownTags";
    private const string DynamicDefinitionClass = DynamicItemRuleSets.DefinitionClass;
    private const string SpecificDungeonsField = "DropsInSpecificDungeons";
    private const string CreatureTable = "CRAICharacter";
    private const string ItemTable = "ItemID";
    private const string AbilityTable = "GameplayAbility";
    private const string CharacterIdField = "CharacterID";
    private const string CharacterTagsField = "CharacterTags";
    private const string CountsTowardScoreField = "CountTowardsDungeonScore";
    private const string UnlockCriteriaField = "UnlockCriteria";

    private readonly AbstractFileProvider _provider;
    private readonly TypeMappings _mappings;

    private readonly IReadOnlySet<string> _multiplyingOps;
    private readonly FAssetData[] _assets;
    private readonly ConstantsTable _constants;
    private readonly EffectCalculationPresets _presets;
    private readonly CreatureAbilityReads _creatureReads;
    private readonly CooldownScaling _cooldowns;
    private readonly AbilityCooldowns _abilityCooldowns;
    private readonly GlobalCooldowns _globalCooldowns;
    private readonly Thresholds _thresholds;
    private AugmentationIndex? _augmentations;

    private readonly Dictionary<string, bool> _spreadSources = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _contestedBands = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _unbindableSpreadRows = new(StringComparer.OrdinalIgnoreCase);

    private readonly IReadOnlyList<TagRecord> _tags;
    private readonly AugmentationIds _augmentationIds;
    private readonly RarityNames _rarities;
    private readonly Dictionary<string, FAssetData> _byPrimaryAssetName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FAssetData> _byAssetName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FAssetData> _petsByTag = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FAssetData> _mountsByTag = new(StringComparer.OrdinalIgnoreCase);

    private const string MountClass = "CRMountData";
    private const string TextureClass = "Texture2D";
    private const string MountIdField = "MountID";
    private const string MountRarityField = "Rarity";
    private readonly HashSet<string> _effectNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lazy<UnreadEffects> _unreadEffects;
    private readonly HashSet<string> _abilityNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Namespaces an ability is named for.</summary>
    private readonly HashSet<string> _ownNamespaces = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Rows an effect binds as its own duration or period.</summary>
    private readonly HashSet<string> _timingRows = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Rows an ability or effect binds.</summary>
    private readonly HashSet<string> _boundRows = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, IReadOnlySet<string>> _rowNamers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The Blueprint, data table and data registry packages naming each row under a talent segment.</summary>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> RowNamers => _rowNamers;

    /// <summary>The cooked package of the asset the name resolves to.</summary>
    public string? PackageOf(string assetName) => FindAsset(assetName)?.PackageName.Text;

    /// <summary>Ability properties holding the effect classes for its cost, cooldowns and charges.</summary>
    private static readonly string[] TimingEffectFields =
    [
        "CostGameplayEffectClass", "CooldownGameplayEffectClass", "CooldownEffectBaseClass", "PaddingCooldownEffectBaseClass",
        "GlobalCooldownGameplayEffectClass", "ChargeGameplayEffectClass",
    ];

    public AbilityPresentationIndex Presentation { get; }
    public EffectIconSources EffectIcons { get; }
    public EffectNameSources EffectNames { get; }
    public GrantedAbilityMappings Mappings { get; }
    public HeroNames Heroes { get; }
    public TokenMagnitudes Magnitudes { get; }
    public TagRequirementTexts TagRequirements { get; }
    public ItemSlots Slots { get; }
    public StatCalculation StatCalculation { get; }

    public ModifierRecipes ModifierRecipes { get; }
    public ItemSlotNames SlotNames { get; }
    public SlotIcons SlotGlyphs { get; }

    public TemperCeilings Tempers { get; }
    public DropItemLevels Drops { get; }
    public DungeonNames Dungeons { get; }
    public ModifierInfo Modifiers { get; }
    public VendorInventories Vendors { get; }
    public ItemSources Sources { get; }

    public ChallengeRewards Challenges { get; }
    public AbilityOwners Owners { get; }
    public ResourcePools Pools { get; }
    public ResourceNames ResourceNames { get; }
    public ResourceGains Gains { get; }

    public TargetCountFalloffs Falloffs { get; }

    public StaggerDeltas Deltas { get; }
    public AoeActorRadii AoeRadii { get; }

    public ProcRolls Rolls { get; }

    public CommitTriggers Commits { get; }

    public EndAbilityPaths EndPaths => _creatureReads.EndPaths;

    public ArmorTypes Armor { get; }
    public HeroItemTable HeroItems { get; }
    public VisualCollections Collections { get; }
    public DynamicItemVisuals DynamicVisuals { get; }
    public ItemTableNames TableNames { get; }
    public ProgressionItems Progression { get; }
    public CustomizationItems Customizations { get; }
    public LocalizedText Localized { get; }
    public MountLore Lore { get; }
    public HeroAttributes HeroAttributes { get; }
    public AttunementTrees AttunementTrees { get; }
    public DynamicItemRuleSets RuleSets { get; }
    public RarityDropChances RarityDrops { get; }
    public DynamicAbilityRanks AbilityRanks { get; }
    public TalentTrees Talents { get; }
    public GemDefinitions Gems { get; }
    public AugmentationRows AugmentationRows { get; }
    public StatEnchants Enchants { get; }
    public DynamicTextRows DynamicText { get; }
    public Settings Settings { get; }
    public AbilityCategories Categories { get; }
    public TypeResolver Types { get; }
    public CreatureStats CreatureStats { get; }
    public CreatureLocations Locations { get; }
    public DungeonLayouts Layouts { get; }
    public DungeonDifficulties DungeonDifficulties { get; }
    public Leagues Leagues { get; }

    public int NamespaceSupplied { get; private set; }

    public int IconsInherited { get; private set; }

    public int NamesInherited { get; private set; }

    public int NamesContested { get; private set; }

    public int IconsContested { get; private set; }

    public int PresetCount => _presets.Count;

    public int SpreadOverrides => _spreadSources.Values.Count(fromRow => fromRow);

    public int SpreadPresetDefaults => _spreadSources.Values.Count(fromRow => !fromRow);

    public IReadOnlyCollection<string> SpreadContested => _contestedBands;

    public IReadOnlyCollection<string> SpreadRowsUnbindable => _unbindableSpreadRows;

    public EntityResolver(AbstractFileProvider provider)
    {
        if (provider.MappingsContainer?.MappingsForGame is not { } mappings)
        {
            throw new InvalidOperationException(
                "No mappings are loaded, so every cooked package reads back as nothing and every table looks " +
                "absent. Set FELLOWSHIP_USMAP to a .usmap for this build, or write " +
                $"mappings/{ExtractorOptions.MappingsPattern} with " +
                "'dotnet run --project src/FellowshipExtractor -- usmap'.");
        }

        _provider = provider;
        _mappings = mappings;
        _assets = [.. AssetRegistry.ReadAssets(provider)];
        var tags = CsvTables.ReadTags(provider).ToArray();
        _tags = CsvTables.Current(tags);
        Superseded = tags.Length - _tags.Count;
        _constants = new ConstantsTable(provider);
        _presets = new EffectCalculationPresets(provider, _assets);
        _creatureReads = new CreatureAbilityReads(provider, mappings, _constants);
        _cooldowns = new CooldownScaling(provider, _assets, _constants);
        _abilityCooldowns = new AbilityCooldowns(provider, _constants, new DataRegistries(provider, _assets));
        _globalCooldowns = new GlobalCooldowns(provider, _constants);
        _thresholds = Thresholds.Read(provider, mappings, _constants);
        _multiplyingOps = Reductions.MultiplyingOps(mappings);

        IndexAssets();
        IndexPets();
        IndexMounts();

        foreach (var tag in _tags)
        {
            if (tag.Table.Equals(EffectTable, StringComparison.OrdinalIgnoreCase)) _effectNames.Add(tag.Name);
            if (tag.Table.Equals(AbilityTable, StringComparison.OrdinalIgnoreCase)) _abilityNames.Add(tag.Name);
        }

        foreach (var name in _abilityNames)
        {
            if (TuningNamespace.For(name, _constants) is { } scope) _ownNamespaces.Add(scope);
        }

        _constants.Hide(UnreadRows());

        _unreadEffects = new(() => new UnreadEffects(
            provider,
            _assets,
            _effectNames.Select(name => (Name: name, Asset: FindAsset(name)))
                .Where(effect => effect.Asset is not null)
                .Select(effect => (effect.Name, effect.Asset!.AssetName.Text, effect.Asset.PackageName.Text))));

        _augmentationIds = new AugmentationIds(_tags);
        var rarities = _rarities = new RarityNames(provider, _assets);

        Presentation = new AbilityPresentationIndex(provider, _assets);
        Mappings = new GrantedAbilityMappings(provider, _assets);
        Slots = new ItemSlots(provider, _assets);
        SlotNames = new ItemSlotNames(provider, _assets);
        SlotGlyphs = new SlotIcons(provider, SlotNames);
        Tempers = new TemperCeilings(provider, rarities);
        Drops = new DropItemLevels(provider, _assets);
        Armor = new ArmorTypes(provider, _assets);
        TableNames = new ItemTableNames(provider, _assets, rarities);
        Progression = new ProgressionItems(provider, _assets, rarities);
        Localized = new LocalizedText(provider);
        Lore = new MountLore(Localized);
        RarityDrops = new RarityDropChances(provider, rarities);
        RuleSets = new DynamicItemRuleSets(provider, _assets, rarities, RarityDrops);
        Gems = new GemDefinitions(provider, _assets, _constants, _augmentationIds, rarities);
        ModifierRecipes = new ModifierRecipes(provider, _assets);
        StatCalculation = new StatCalculation(provider, _assets, SlotNames, Armor, RuleSets, ModifierRecipes);

        AugmentationRows = new AugmentationRows(
            provider, _assets, _constants, _augmentationIds,
            new AugmentationCategoryNames(provider, _assets, StatCalculation.SlotDefinitions, ModifierRecipes.Types));

        AttunementTrees = new AttunementTrees(provider, _assets, _tags, AugmentationRows.MaxRank);

        AbilityRanks = new DynamicAbilityRanks(provider, _assets, _tags, _augmentationIds, SlotNames);

        Collections = new VisualCollections(provider, _assets);
        HeroItems = new HeroItemTable(provider, _assets, Armor, SlotNames, Collections, rarities);
        Heroes = new HeroNames(provider, _assets, Armor, HeroItems.PrimaryStatByHero);
        Magnitudes = new TokenMagnitudes(provider, _constants, mappings, Heroes, Appliers, NameOf);

        var heroes = Heroes;
        var owners = Task.Run(() => new AbilityOwners(provider, _assets, _tags, heroes, _constants));
        Enchants = new StatEnchants(provider, AugmentationRows, _constants, Heroes);
        HeroAttributes = new HeroAttributes(provider, Heroes);
        TagRequirements = new TagRequirementTexts(provider, _assets, _constants);
        DynamicText = new DynamicTextRows(provider, _assets, _constants, Heroes, NameOf);

        DynamicVisuals = new DynamicItemVisuals(provider, _assets, Collections, rarities, RarityDrops);

        Talents = new TalentTrees(
            provider, _assets, _tags, Heroes,
            new TalentDescriptions(provider, _constants, _presets, mappings, _unbindableSpreadRows, NameOf));

        Dungeons = new DungeonNames(provider, _assets);
        Customizations = new CustomizationItems(provider, _assets, rarities, Heroes, Dungeons);
        Modifiers = new ModifierInfo(provider, _assets);
        Vendors = new VendorInventories(provider, _assets);
        Challenges = new ChallengeRewards(provider, _assets);
        Sources = new ItemSources(provider, _assets, Dungeons, Vendors, Challenges, HeroItems, Drops, Heroes);

        Leagues = new Leagues(provider, _assets);
        CreatureStats = new CreatureStats(provider, Leagues);

        string[] creatures =
        [
            .. _tags.Where(tag => tag.Table.Equals(CreatureTable, StringComparison.OrdinalIgnoreCase))
                .Select(tag => tag.Name),
        ];

        var dungeons = Dungeons;
        var placements = Task.Run(() =>
        {
            var loads = new PackageLoads(provider);

            return (
                Locations: new CreatureLocations(provider, loads, dungeons, creatures),
                Layouts: new DungeonLayouts(provider, loads, dungeons, creatures));
        });
        DungeonDifficulties = new DungeonDifficulties(provider, _assets, Leagues.Of(LeagueKind.Eternal));

        Categories = new AbilityCategories(provider);

        Settings = new Settings(
            provider, _assets, Heroes, rarities, Categories, StatCalculation, Gems.Types,
            SlotGlyphs, new RarityOrnaments(provider, rarities), new TalentTierPlates(provider),
            new RarityColorRows(provider, rarities),
            new SectionHeadingRows(provider), Tempers, Drops, new GlyphWording(provider, _constants),
            CreatureStats, Leagues, new ItemSettings(provider, SlotNames, Gems, rarities), Enchants, AttunementTrees,
            ModifierRecipes, new TooltipWidgetText(provider, _assets, SlotNames), new AbilityTooltipTexts(provider, _assets),
            new EnemySettings(provider, _assets, _constants, _presets),
            StaggerComponent.Read(provider, _constants),
            GameModeRespawn.Read(provider, _assets, _constants),
            SpiritPointGains.Read(provider, _constants),
            RunRewards.Read(provider, Leagues, rarities));

        EffectIcons = new EffectIconSources(
            _tags, _effectNames, Presentation, tag => LoadDefaultObject(FindAsset(tag.Name)));

        EffectNames = new EffectNameSources(
            _tags, _effectNames, tag => LoadDefaultObject(FindAsset(tag.Name)), PrintedName, LoadClassDefault,
            (tag, cdo) => NameOf(tag.Name, cdo), Dependents);

        Types = new TypeResolver(
            _tags, Talents, Gems, AugmentationRows, Mappings, Dungeons, Progression, Customizations, TableNames, Heroes,
            _mountsByTag.Keys);

        Owners = owners.GetAwaiter().GetResult();
        Pools = new ResourcePools(provider, Heroes, _constants);
        ResourceNames = new ResourceNames(Pools, Heroes);

        Gains = new ResourceGains(
            provider, mappings, _constants, Pools, Owners, Heroes, ResourceNames, _tags,
            name => LoadDefaultObject(FindAsset(name)));

        Falloffs = new TargetCountFalloffs(provider, mappings, _constants, _tags, name => LoadDefaultObject(FindAsset(name)));
        Deltas = new StaggerDeltas(provider, _constants, _tags, name => LoadDefaultObject(FindAsset(name)));
        AoeRadii = new AoeActorRadii(provider, mappings, _constants, _abilityNames, name => LoadDefaultObject(FindAsset(name)));
        Rolls = new ProcRolls(_constants, provider);
        Commits = new CommitTriggers(provider, _effectNames, name => Owned(name, EffectTable));

        (Locations, Layouts) = placements.GetAwaiter().GetResult();
    }

    private Dictionary<string, EffectNameSource>? _traitGrantees;

    /// <summary>The item trait each ability with no name of its own is granted by, where the row has no category.</summary>
    private Dictionary<string, EffectNameSource> TraitGrantees => _traitGrantees ??= ReadTraitGrantees();

    private Dictionary<string, EffectNameSource> ReadTraitGrantees()
    {
        var grantees = new Dictionary<string, EffectNameSource>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, row) in AugmentationRows.ByTag)
        {
            if (row is not { CategoryTag: null, AugmentationPath: { } path }) continue;
            if (FindTag(AugmentationRows.Table, name) is not { } tag) continue;

            var augmentation = AbilityPresentationIndex.AssetName(path);
            var origin = new IconSource(AugmentationRows.Table, tag.NetId, name);

            foreach (var granted in Owners.GrantedBy(augmentation.EndsWith("_C", StringComparison.Ordinal) ? augmentation[..^2] : augmentation))
            {
                grantees.TryAdd(granted, new EffectNameSource(row.DisplayName, origin));
            }
        }

        return grantees;
    }

    private string? PrintedName(TagRecord tag, UObject cdo)
    {
        if (tag.Table.Equals(TalentTrees.AugmentationTable, StringComparison.OrdinalIgnoreCase))
        {
            if (Talents.ForAugmentation(tag.Name)?.DisplayName is { } talent) return talent;
            if (Gems.ForAugmentation(tag.Name)?.DisplayName is { } node) return node;
            if (Enchants.ForAugmentation(tag.NetId)?.Name is { } enchant) return enchant;
            if (AugmentationRows.ForAugmentation(tag.NetId)?.DisplayName is { } augmentation) return augmentation;
        }

        return Display.From(Presentation.Find(tag.Name)?.Row, cdo).Name;
    }

    private IEnumerable<string> Dependents(UObject cdo) =>
        ActorDependencies.Of(cdo, _provider) is { } dependency
            ? new[] { dependency.AppliedToTheInstigator, dependency.AppliedToTheOwner }.OfType<string>()
            : [];

    private static string ShortRuleSet(string tagName) =>
        tagName.StartsWith(RuleSetPrefix, StringComparison.OrdinalIgnoreCase)
            ? tagName[RuleSetPrefix.Length..]
            : tagName;

    public int ConstantCount => _constants.Count;

    public IReadOnlyList<TagRecord> Tags => _tags;

    public int Superseded { get; }

    public TagRecord? FindTag(string table, string id)
    {
        var wantsId = int.TryParse(id, out var netId);

        foreach (var tag in _tags)
        {
            if (!tag.Table.Equals(table, StringComparison.OrdinalIgnoreCase)) continue;
            if (wantsId ? tag.NetId == netId : tag.Name.Equals(id, StringComparison.OrdinalIgnoreCase)) return tag;
        }

        return null;
    }

    public IReadOnlyList<Entity> Resolve(TagRecord tag, IconWriter? icons)
    {
        var asset = FindAsset(tag.Name);
        var cdo = LoadDefaultObject(asset);
        var presentation = Presentation.Find(tag.Name);
        var text = (IPropertyHolder?)presentation?.Row ?? EffectUiData.Find(cdo);
        var display = Display.From(text, cdo);

        var variants = cdo is null ? [] : HeroVariants.Collect(cdo, Heroes);

        var restricted = variants.Count > 0;

        var body = Body(cdo, asset?.AssetName.Text ?? tag.Name, display, text, icons);
        if (cdo is not null) body = FillFrom(body, GrantedAbilities(cdo, icons));

        var (granted, grantedPath) = ResolveGranted(cdo, variants, restricted, icons);

        var ruleSet = cdo is null ? null : PropertyWalk.GetString(cdo, RuleSetField);

        var entity = body with
        {
            Table = tag.Table,
            NetId = tag.NetId,
            Name = tag.Name,
            Slot = IsDynamicDefinition(asset) && cdo is not null
                ? SlotNames.ByOrdinal(PropertyWalk.AsOrdinal(PropertyWalk.Get(cdo, SlotOrdinalField)?.GenericValue) ?? 0)?.Shipped
                : null,
            GemSlot = RuleSets.HasGemSocket(ruleSet) ? true : null,
            UniqueEquipped = IsDynamicDefinition(asset) && cdo is not null &&
                PropertyWalk.Get(cdo, HeroItemTable.UniqueField)?.GenericValue is true ? true : null,
            AttunementTree = cdo is null ? null : AttunementTrees.Named(PropertyWalk.GetString(cdo, AttunementTrees.ItemField)),
            RuleSet = ruleSet is null ? null : ShortRuleSet(ruleSet),
            Rarities = cdo is null ? null : Empty(DynamicVisuals.Rarities(cdo)),
            Stats = cdo is null ? null : Empty(Slots.For(cdo, StatCalculation)),
            Grants = granted,
            GrantsId = _augmentationIds.For(grantedPath),
            LegendaryStats = cdo is null ? null : Empty(LegendaryStats(cdo, icons)),
            LegendaryStatIds = cdo is null ? null : Empty(LegendaryStatIds(cdo)),
            UntaggedLegendaryStats = cdo is null ? null : Empty(UntaggedLegendaryStats(cdo, icons)),
            Variants = Empty(variants),
        };

        entity = WithTableText(entity, tag.Name, icons);
        entity = WithAbilityRank(entity, cdo, icons);

        if (HeroItems.Find(tag.Name) is { } fixedItem) entity = WithFixedItem(entity, fixedItem, icons);

        entity = WithProvenance(entity, tag, asset, cdo);

        if ((tag.Table.Equals(AbilityTable, StringComparison.OrdinalIgnoreCase) ||
             tag.Table.Equals(EffectTable, StringComparison.OrdinalIgnoreCase)) &&
            Spellings(tag.Name).All(spelling => FindAsset(spelling) is null))
        {
            entity = entity with { Uncooked = true };
        }

        entity = WithOwners(entity, tag);

        if (cdo is not null && tag.Table.Equals(AbilityTable, StringComparison.OrdinalIgnoreCase) &&
            Owners.CreatureOf(tag.Name) is not null)
        {
            var facts = _creatureReads.Of(cdo);

            entity = entity with
            {
                TargetAcquisition = facts.TargetAcquisition,
                TargetSelection = facts.TargetSelection,
                CastInterruptible = facts.CastInterruptible,
                ChannelInterruptible = facts.ChannelInterruptible,
                ChangeTargetOnTaunt = facts.ChangeTargetOnTaunt,
                AutoAttack = facts.AutoAttack,
                Area = facts.Area,
                Projectile = facts.Projectile,
                BlockAbilitiesWithTag = facts.BlockAbilitiesWithTag,
                InterruptCooldownDuration = facts.InterruptCooldownDuration,
                EndAbilityPaths = facts.EndAbilityPaths,
                FieldSources = FieldSources.Set(
                    entity.FieldSources, nameof(Entity.InterruptCooldownDuration), facts.InterruptCooldownSource),
            };
        }

        if (cdo is not null && tag.Table.Equals(AbilityTable, StringComparison.OrdinalIgnoreCase))
        {
            entity = entity with
            {
                ScaleTimeWithAttackSpeed = AbilityTaskReads.ScalesWithAttackSpeed(cdo, _provider) ? true : null,
                ChannelingData = AbilityTaskReads.Channeling(cdo, _provider),
                DamageModificationTasks = Empty(DamageModificationTasks.Of(cdo, _mappings)),
                Curves = Empty(EvaluatedCurves.Of(cdo)),
                InheritedAbilityTags = Empty(AbilityTaskReads.AbilityTags(cdo, _provider)),
                ActivationBlockedTags = Empty(AbilityTaskReads.ActivationBlockedTags(cdo, _provider)),
                LogAsADifferentAbility = Owned(CombatLogIds.LogAsADifferentAbility(cdo, _provider), AbilityTable),
            };
        }

        if (cdo is not null && tag.Table.Equals(EffectTable, StringComparison.OrdinalIgnoreCase))
        {
            var policy = DurationPolicies.Of(cdo, _provider, _mappings);
            var healthPolicy = MaxHealthPolicies.Of(cdo, _provider, _mappings);
            var logged = CombatLogIds.Of(cdo, _provider, _mappings);
            var hits = _presets.Executes(cdo);
            var stack = policy == DurationPolicies.Instant ? null : EffectStacks.Of(cdo, _provider, _mappings);

            entity = entity with
            {
                MaxStacks = stack is null ? null : entity.MaxStacks,
                FieldSources = stack is null
                    ? FieldSources.Set(entity.FieldSources, nameof(Entity.MaxStacks), null)
                    : entity.FieldSources,
                StackingType = stack?.StackingType,
                StackDurationRefreshPolicy = stack?.DurationRefreshPolicy,
                StackPeriodResetPolicy = stack?.PeriodResetPolicy,
                StackExpirationPolicy = stack?.ExpirationPolicy,
                DenyOverflowApplication = stack?.DenyOverflowApplication == true ? true : null,
                ClearStackOnOverflow = stack?.ClearStackOnOverflow == true ? true : null,
                OverflowEffectNames = stack is { OverflowEffects.Count: > 0 } ? stack.OverflowEffects : null,
                SilentStack = EffectStacks.SilentStack(cdo, _provider) ? true : null,
                RecaptureSourceAttributesBeforeEveryExecution = EffectStacks.Recaptures(cdo, _provider) ? true : null,
                VisualDisplayName = logged.VisualDisplayName,
                AlwaysUseVisualDisplayName = logged.AlwaysUseVisualDisplayName ? true : null,
                LogIdClass = hits ? logged.IdClass(policy) : null,
                LoggedUnder = hits ? LoggedUnder(tag, logged, policy) : null,
                LogsEffectEvents = CombatLogIds.LogsEffectEvents(cdo, logged, policy, _provider) ? true : null,
                AbsorbPool = AbsorbPools.Of(cdo, _mappings),
                InstigatorDependencyEffectName = ActorDependencies.Of(cdo, _provider)?.AppliedToTheInstigator,
                OwnerDependencyEffectName = ActorDependencies.Of(cdo, _provider)?.AppliedToTheOwner,
                ActorDependency = ActorDependencies.IsDependent(cdo, _provider) ? true : null,
                Unread = _unreadEffects.Value.Holds(tag.Name) ? true : null,
                CalculationPreset = _presets.Executed(cdo),
                ExpertiseScaling = ExpertiseScalings.OfEffect(cdo, _presets.Executed(cdo), _presets.Rows, _provider),
                TargetTags = Empty(AbilityTaskReads.GrantedTags(cdo, _provider)),
                ApplicationIgnoreTags = Empty(ApplicationTagRequirements.IgnoreTags(cdo, _provider)),
                ApplierTags = hits || EffectAssetTags.Of(cdo, _provider).Any(EffectAssetTags.IsSchool) ? entity.ApplierTags : null,
                Executions = Empty(AbilityTaskReads.Executions(cdo, _provider)),
                DurationPolicy = policy,
                Infinite = policy == DurationPolicies.Infinite ? true : null,
                MaxHealthModificationPolicy = healthPolicy?.OnModification,
                MaxHealthOnRemovedPolicy = healthPolicy?.OnRemoved,
            };
        }

        entity = WithSpentResource(entity, display, tag, cdo);
        entity = WithGeneratedResources(entity);
        entity = WithSuppliedDuration(entity, cdo, tag);
        entity = WithAoeActorRadius(entity, tag);
        entity = WithOwnTimings(entity);
        entity = WithStatedTimings(entity, cdo, tag);
        entity = WithAssignedModifiers(entity, cdo, tag);
        entity = WithTicks(entity, cdo, tag);
        entity = WithSetByCallerScaling(entity, cdo, tag);

        if (tag.Table.Equals(AbilityTable, StringComparison.OrdinalIgnoreCase))
        {
            entity = entity with { CommitTriggers = Empty(Commits.Of(cdo)) };
        }

        if (cdo is not null && tag.Table.Equals(EffectTable, StringComparison.OrdinalIgnoreCase))
        {
            entity = entity with { EffectTags = Empty(EffectTags(cdo)) };
        }

        if (tag.Table.Equals(TalentTrees.AugmentationTable, StringComparison.OrdinalIgnoreCase))
        {
            if (DynamicText.ForTag(tag.Name) is { } sentences)
            {
                entity = entity with { DescriptionsByHero = sentences };
            }

            entity = entity with { Granted = Empty(Granting(tag.Name)) };

            if (Talents.ForAugmentation(tag.Name) is { } talent) entity = WithTalent(entity, talent, icons);
            if (Gems.ForAugmentation(tag.Name) is { } node) entity = WithGemNode(entity, node, icons);
            if (Enchants.ForAugmentation(tag.NetId) is { } enchant)
            {
                entity = entity with
                {
                    DisplayName = entity.DisplayName ?? enchant.Name,
                    NameByPrimaryStat = enchant.NameByPrimaryStat,
                    Placeholders = Overlaid(entity.Placeholders, enchant.Placeholders),
                };
            }

            if (AugmentationRows.ForAugmentation(tag.NetId) is { } grantingAugmentation)
            {
                entity = WithGrantorText(entity, grantingAugmentation.DisplayName, grantingAugmentation.Description, grantingAugmentation.IconPath, icons);
            }
        }

        if (tag.Table.Equals(CreatureTable, StringComparison.OrdinalIgnoreCase))
        {
            entity = WithCreature(entity, tag, cdo);
        }

        if (tag.Table.Equals(TypeResolver.LevelTable, StringComparison.OrdinalIgnoreCase) &&
            Dungeons.Find(tag.Name) is { } dungeon)
        {
            entity = WithDungeon(entity, dungeon, icons);
        }

        if (tag.Table.Equals(ModifierInfo.Table, StringComparison.OrdinalIgnoreCase) &&
            Modifiers.ForTag(tag.Name) is { } modifier)
        {
            entity = WithModifier(entity, modifier, icons);
        }

        if (tag.Table.Equals(HeroNames.Table, StringComparison.OrdinalIgnoreCase) &&
            Heroes.ForTag(tag.Name) is { } hero)
        {
            entity = WithHero(entity, hero, icons);
        }

        entity = entity with { Type = Types.Of(tag, entity, asset?.PackageName.Text) };

        if (Owners.DisabledInSet(tag.Name) ||
            Owners.GrantedByDisabledTalentsAlone(tag.Name) ||
            (presentation is not null &&
             PropertyWalk.Get(presentation.Row, AbilityOwners.EnabledInGameField)?.GenericValue is false) ||
            (IsDynamicDefinition(asset) && cdo is not null &&
             PropertyWalk.Get(cdo, AbilityOwners.EnabledInGameField)?.GenericValue is false))
        {
            entity = entity with { EnabledInGame = false };
        }

        if (entity.Type is EntityType.CompanionPet &&
            LoadDefaultObject(_petsByTag.GetValueOrDefault(tag.Name)) is { } pet)
        {
            entity = entity with { Acquire = PropertyWalk.GetText(pet, UnlockCriteriaField) };
        }

        if (entity.Type is EntityType.Mount)
        {
            entity = entity with { Lore = Lore.For(tag.Name) };

            if (LoadDefaultObject(_mountsByTag.GetValueOrDefault(tag.Name)) is { } mount)
            {
                var tier = _rarities.Tier(PropertyWalk.Get(mount, MountRarityField)?.GenericValue);

                entity = entity with
                {
                    Acquire = PropertyWalk.GetText(mount, UnlockCriteriaField),
                    Rarity = _rarities.Label(tier),
                    RarityTier = tier,
                };
            }
        }

        if (entity.DisplayName is null)
        {
            if (EffectNames.For(tag.Name) is { } named)
            {
                entity = entity with
                {
                    DisplayName = named.DisplayName,
                    NameInheritedFrom = named.Origin,
                    NameByPrimaryStat = named.Origin.Table.Equals(TalentTrees.AugmentationTable, StringComparison.OrdinalIgnoreCase)
                        ? Enchants.ForAugmentation(named.Origin.NetId)?.NameByPrimaryStat
                        : null,
                };
                NamesInherited++;
            }
            else if (EffectNames.Disagrees(tag.Name))
            {
                NamesContested++;
            }
            else if (TraitGrantees.GetValueOrDefault(tag.Name) is { } trait)
            {
                entity = entity with { DisplayName = trait.DisplayName, NameInheritedFrom = trait.Origin };
                NamesInherited++;
            }
            else if (entity.Unread is true &&
                     _unreadEffects.Value.Holders(tag.Name) is [var holder] &&
                     EffectNames.ForPackage(holder) is { } held)
            {
                entity = entity with { DisplayName = held.DisplayName, NameInheritedFrom = held.Origin };
                NamesInherited++;
            }
        }

        if (entity is { Icon: null, DisplayName: not null })
        {
            if (EffectIcons.For(tag.Name) is { } source && IconName(source.IconPath, icons) is { } file)
            {
                entity = entity with { Icon = file, IconInheritedFrom = source.Origin };
                IconsInherited++;
            }
            else if (EffectIcons.Disagrees(tag.Name))
            {
                IconsContested++;
            }
        }

        entity = entity with { FieldSources = FieldSources.Finished(entity, _constants) };

        if (entity.NameByPrimaryStat is { } byStat)
        {
            return
            [
                .. byStat.Select(named => entity with
                {
                    DisplayName = named.Value,
                    PrimaryStat = named.Key,
                    NameByPrimaryStat = null,
                }),
            ];
        }

        if (tag.Table.Equals(TalentTrees.SlotTable, StringComparison.OrdinalIgnoreCase) &&
            Talents.InSlot(tag.NetId) is { Count: > 0 } occupants)
        {
            return TalentTrees.Expand(entity, occupants, icons);
        }

        return cdo is not null && ItemNames.Read(cdo) is { } naming
            ? ItemVariants.Expand(entity, naming, Heroes, DynamicTextures(cdo, icons), WearsArmor)
            : [entity];
    }

    /// <summary>
    /// The shipping binary gives a weapon an armor type for <c>CharacterID.Hero.Warmaster</c> alone.
    /// </summary>
    private bool WearsArmor(Entity item, string codename) =>
        item.Slot is { } slot &&
        (HeroItems.ArmoredSlots.Contains(slot) ||
         (slot.Equals(WeaponSlot, StringComparison.OrdinalIgnoreCase) &&
          codename.Equals(ArmoredWeaponHero, StringComparison.OrdinalIgnoreCase)));

    private HeroTextures DynamicTextures(UObject cdo, IconWriter? icons)
    {
        var mappingKey = PropertyWalk.GetString(cdo, VisualKeyField);
        var slot = SlotNames.ByOrdinal(PropertyWalk.AsOrdinal(PropertyWalk.Get(cdo, SlotOrdinalField)?.GenericValue) ?? 0);

        return codename =>
        [
            .. DynamicVisuals.Icons(mappingKey, codename, slot?.Type)
                .Select(entry => (entry.Rarity, Image: IconName(entry.IconPath, icons, entry.Rarity)))
                .Where(entry => entry.Image is not null)
                .Select(entry => new RarityImage(entry.Rarity, entry.Image!)),
        ];
    }

    private Entity WithAbilityRank(Entity entity, UObject? cdo, IconWriter? icons)
    {
        if (entity.NetId is not { } netId) return entity;
        if (AbilityRanks.For(netId) is not { } row) return entity;

        return entity with
        {
            AbilityMaxRank = row.MaxRank,
            PoolSlots = row.Slots,
            AbilityRank = row.NetId,
            IconHovered = cdo is null ? null : IconName(PropertyWalk.GetString(cdo, HoveredIconField), icons),
        };
    }

    private Entity WithTableText(Entity entity, string tagName, IconWriter? icons)
    {
        if (AugmentationRows.ForTag(tagName) is { } augmentation)
        {
            var enchant = augmentation.Augmentation is { } granting ? Enchants.ForAugmentation(granting) : null;

            return entity with
            {
                DisplayName = entity.DisplayName ?? enchant?.Name ?? augmentation.DisplayName,
                Description = entity.Description ?? enchant?.Description ?? augmentation.Description,
                Placeholders = entity.Placeholders ?? enchant?.Placeholders ?? augmentation.Placeholders,
                AugmentationCategoryTag = augmentation.CategoryTag,
                AugmentationCategory = augmentation.Category,
                MaxRank = augmentation.MaxRank,
                RandomChance = augmentation.RandomChance,
                Augmentation = augmentation.Augmentation,
                RankRuns = augmentation.Runs,
                Icon = entity.Icon ?? IconName(augmentation.IconPath, icons),
                NameByPrimaryStat = enchant?.NameByPrimaryStat,
                EnchantStats = enchant?.Stats,
            };
        }

        if (Gems.ForType(tagName) is { } gem)
        {
            return entity with
            {
                DisplayName = entity.DisplayName ?? gem.DisplayName,
                GemType = gem.DisplayName,
                GemAttribute = gem.Attribute,
                GemOverflow = WithOverflow(gem.Overflow, icons),
            };
        }

        if (Gems.ForSize(tagName) is { } size)
        {
            return entity with
            {
                DisplayName = entity.DisplayName ?? size.DisplayName,
                GemType = size.TypeName,
                GemTier = size.Tier,
                GemPower = size.Power,
                Rarity = size.Rarity,
                RarityTier = size.RarityTier,
                Icon = entity.Icon ?? IconName(size.IconPath, icons),
            };
        }

        if ((TableNames.Find(tagName) ?? Progression.Find(tagName)) is { } row)
        {
            return entity with
            {
                DisplayName = entity.DisplayName ?? row.DisplayName,
                Description = entity.Description ?? row.Description,
                Rarity = entity.Rarity ?? row.Rarity,
                RarityTier = entity.RarityTier ?? row.RarityTier,
                Icon = entity.Icon ?? IconName(row.IconPath, icons),
                EnabledInGame = row.EnabledInGame ? entity.EnabledInGame : false,
            };
        }

        if (Customizations.Find(tagName) is { } customization)
        {
            return entity with
            {
                DisplayName = entity.DisplayName ?? customization.DisplayName,
                Description = entity.Description ?? customization.Description,
                Acquire = customization.Acquire,
                TitleText = customization.TitleText,
                Rarity = entity.Rarity ?? customization.Rarity,
                RarityTier = entity.RarityTier ?? customization.RarityTier,
                Icon = entity.Icon ?? IconName(customization.IconPath, icons),
            };
        }

        return entity;
    }

    private static Entity WithGemNode(Entity entity, GemNode node, IconWriter? icons) => entity with
    {
        DisplayName = node.DisplayName ?? entity.DisplayName,
        Description = node.Description ?? entity.Description,
        Placeholders = node.Placeholders ?? entity.Placeholders,
        GemType = node.TypeName,
        GemNode = node.Node,
        RequiredGemPower = node.RequiredPower,
        Replaces = node.Replaces,
        Icon = IconName(node.IconPath, icons) ?? entity.Icon,
    };

    private static GemOverflow? WithOverflow(GemOverflow? overflow, IconWriter? icons) =>
        overflow is null ? null : overflow with { Icon = IconName(overflow.Icon, icons) };

    private static string? IconName(string? iconPath, IconWriter? icons, string? rarity = null) =>
        iconPath is null ? null : icons?.Invoke(iconPath, rarity);

    private IReadOnlyDictionary<string, string>? TextureByRarity(string? iconPath, IconWriter? icons)
    {
        if (iconPath is null || icons is null || !Collections.Renders.Contains(iconPath)) return null;

        var spread = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var rarity in Settings.Rarities)
        {
            if (icons(iconPath, rarity.Name) is { } image) spread[rarity.Name] = image;
        }

        return spread.Count == 0 ? null : spread;
    }

    private Entity WithOwners(Entity entity, TagRecord tag)
    {
        var claimed = Owners.HeroesOf(tag.Name).Select(hero => Heroes.Shipped(hero) ?? hero).ToArray();
        var owner = Owned(Owners.CreatureOf(tag.Name), CreatureTable)
            ?? Owned(Owners.OutsiderOf(tag.Name), ItemTable);

        var applier = tag.Table.Equals(EffectTable, StringComparison.OrdinalIgnoreCase)
            ? Owners.ApplierOf(tag.Name)
            : null;

        var appliedBy = Owned(applier, AbilityTable);
        var linked = Links(tag);

        if (claimed.Length == 0 && owner is null && appliedBy is null && linked is null) return entity;

        return entity with
        {
            OwningHeroes = Empty(claimed),
            Owner = owner,
            AppliedBy = applier is null ? Owned(Owners.LinkParentOf(tag.Name), EffectTable) : appliedBy,
            ApplierTags = appliedBy is null ? null : Empty(Owners.AbilityTagsOf(applier!)),
            LinkedBy = linked,
        };
    }

    private IReadOnlyList<LinkedEffectSource>? Links(TagRecord tag)
    {
        if (!tag.Table.Equals(EffectTable, StringComparison.OrdinalIgnoreCase)) return null;

        var links = new List<LinkedEffectSource>();

        foreach (var link in Owners.LinksOf(tag.Name))
        {
            if (Owned(link.Parent, EffectTable) is not { } parent) continue;

            links.Add(new LinkedEffectSource(parent, link.ApplyTo)
            {
                RequiredSourceTags = Empty(link.RequiredSourceTags),
                RequiredTargetTags = Empty(link.RequiredTargetTags),
                BannedSourceTags = Empty(link.BannedSourceTags),
                Flags = link.Flags,
            });
        }

        return Empty(links);
    }

    public int SpentResourcesResolved { get; private set; }

    private readonly HashSet<UObject> _pooledCosts = [];

    private Func<string, double?> CapturedBy(string? assetName) => attribute =>
    {
        if (assetName is null) return null;

        var values = Owners.HeroesOf(assetName)
            .Select(hero => Pools.Captured(Heroes.Shipped(hero) ?? hero, attribute))
            .Distinct()
            .ToArray();

        return values is [{ } value] ? value : null;
    };

    private Func<string, double?> SpentFrom(string? assetName)
    {
        var captured = CapturedBy(assetName);

        return attribute => Pools.Channels.Contains(attribute) ? 0 : captured(attribute);
    }

    private Entity WithSpentResource(Entity entity, Display display, TagRecord tag, UObject? cdo)
    {
        if (entity.Cost is not { } fraction || fraction == 0) return entity;
        if (cdo is not null && _pooledCosts.Contains(cdo)) return entity;
        if (!display.CostIsFraction && !Fractional(tag)) return entity;

        var pools = (entity.OwningHeroes ?? [])
            .Select(Pools.Of)
            .Where(pool => pool is not null)
            .Distinct()
            .ToArray();

        if (pools is not [{ } pool])
        {
            throw new InvalidOperationException(
                $"{entity.Name} spends {fraction} of the resource pool its presentation row prints as a " +
                $"percentage, and {(pools.Length == 0 ? "no hero it belongs to fills one" : "its heroes fill pools of different sizes")}, " +
                "so the amount it actually costs is unreadable and the fraction would export as the amount.");
        }

        SpentResourcesResolved++;

        return entity with
        {
            Cost = fraction * pool,
            FieldSources = FieldSources.Set(
                entity.FieldSources,
                nameof(Entity.Cost),
                FieldSources.As(FieldSources.Get(entity.FieldSources, nameof(Entity.Cost)), ResourceGains.PoolFraction)),
        };
    }

    private bool Fractional(TagRecord tag)
    {
        if (Owners.ApplierOf(tag.Name) is not { Length: > 0 } applier) return false;

        return Display.From(Presentation.Find(applier)?.Row, null).CostIsFraction;
    }

    private Entity WithGeneratedResources(Entity entity)
    {
        if (entity.Generates is not { Count: > 0 } gains) return entity;

        return entity with { Generates = Empty(Gains.Joined(gains, entity.OwningHeroes)) };
    }

    public int SetByCallerDurationsScanned { get; private set; }

    private readonly List<string> _suppliedDurations = [];

    public IReadOnlyCollection<string> SetByCallerDurationsRecovered => _suppliedDurations;

    private Entity WithSuppliedDuration(Entity entity, UObject? cdo, TagRecord tag)
    {
        if (entity.Duration is not null) return entity;
        if (!tag.Table.Equals(EffectTable, StringComparison.OrdinalIgnoreCase)) return entity;
        if (SetByCallerDurations.DeclaredTag(cdo, _mappings) is not { } supplied) return entity;

        SetByCallerDurationsScanned++;

        var applier = Owners.ApplierOf(tag.Name);
        if (applier is null or AbilityOwners.Contested) return entity;
        if (LoadDefaultObject(FindAsset(applier)) is not { } ability) return entity;

        var recovered = SetByCallerDurations.From(ability, supplied, _constants);
        if (recovered.Duration is not { } duration) return entity;

        _suppliedDurations.Add(
            $"{tag.Name} from {applier} assigning {supplied}: {recovered.Derivation}");
        DurationsFromSetByCaller++;

        return entity with
        {
            Duration = duration,
            DurationGates = recovered.Gates.Count == 0 ? entity.DurationGates : recovered.Gates,
            FieldSources = FieldSources.Set(entity.FieldSources, nameof(Entity.Duration), recovered.Source),
        };
    }

    private readonly List<string> _aoeActorRadii = [];

    public IReadOnlyCollection<string> AoeActorRadiiRecovered => _aoeActorRadii;

    /// <summary>
    /// An effect with no radius of its own has the <c>AoeRadius</c> an ability graph sets on the AoE actor with the
    /// effect's spec. The actor applies the effect inside that sphere alone.
    /// </summary>
    private Entity WithAoeActorRadius(Entity entity, TagRecord tag)
    {
        if (entity.Radius is not null) return entity;
        if (!tag.Table.Equals(EffectTable, StringComparison.OrdinalIgnoreCase)) return entity;
        if (AoeRadii.Radius(tag.Name) is not var (radius, source)) return entity;

        var specs = AoeRadii.Of(tag.Name);
        _aoeActorRadii.Add(
            $"{tag.Name} = {radius} from {string.Join(", ", specs.Select(each => $"{each.Ability} on {each.Actor}").Distinct(StringComparer.Ordinal))}");

        return entity with
        {
            Radius = radius,
            FieldSources = FieldSources.Set(entity.FieldSources, nameof(Entity.Radius), source),
        };
    }

    /// <summary>
    /// An effect's duration and period are its own: a duration under the <c>HasDuration</c> policy alone, and a period
    /// where it or a Blueprint parent states a <c>Period</c>. A row of either name under the effect's namespace is
    /// another asset's otherwise. Carrion Onslaught's proc states the 12 seconds and its dropper the period of 2.
    /// An <c>Instant</c> effect has neither of its own, and its record has those of the ability or the actor applying it.
    /// </summary>
    private Entity WithStatedTimings(Entity entity, UObject? cdo, TagRecord tag)
    {
        if (cdo is null || !tag.Table.Equals(EffectTable, StringComparison.OrdinalIgnoreCase)) return entity;
        if (entity.DurationPolicy == DurationPolicies.Instant) return entity;

        if (entity.Duration is not null && entity.DurationPolicy != DurationPolicies.HasDuration)
        {
            entity = entity with
            {
                Duration = null,
                FieldSources = FieldSources.Set(entity.FieldSources, nameof(Entity.Duration), null),
            };
        }

        if (entity.Period is not null && ClassDefaults.Inherited(cdo, PeriodField, _provider) is null)
        {
            entity = entity with
            {
                Period = null,
                FieldSources = FieldSources.Set(entity.FieldSources, nameof(Entity.Period), null),
            };
        }

        return entity;
    }

    private const string PeriodField = "Period";
    private const string DurationRowField = "DurationMagnitude.ScalableFloatMagnitude";

    private static Entity WithOwnTimings(Entity entity) =>
        entity.Placeholders is { } placeholders && placeholders.Values.Any(placeholder => OwnTiming(entity, placeholder) is not null)
            ? entity with
            {
                Placeholders = placeholders.ToDictionary(
                    entry => entry.Key,
                    entry => OwnTiming(entity, entry.Value) is { } seconds ? entry.Value with { Value = seconds } : entry.Value,
                    StringComparer.Ordinal),
            }
            : entity;

    private static double? OwnTiming(Entity entity, Placeholder placeholder) =>
        placeholder is
        {
            Value: null, Coefficient: null, Text: null,
            Token: { Type: TokenMagnitudes.PresetCalculation, Object: null } token,
        }
            ? token.Calculation switch
            {
                TokenMagnitudes.Duration or TokenMagnitudes.RemainingDuration => entity.Duration,
                TokenMagnitudes.Period => entity.Period,
                _ => null,
            }
            : null;

    private const string AbilityPrefix = "GA_";
    private const string EffectPrefix = "GE_";

    private IEnumerable<UObject> Appliers(string effect)
    {
        string?[] named = [Owners.ApplierOf(effect), PrefixAbility(effect)];

        foreach (var name in named.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (name != AbilityOwners.Contested && LoadDefaultObject(FindAsset(name)) is { } ability) yield return ability;
        }
    }

    private string? PrefixAbility(string effect)
    {
        if (!effect.StartsWith(EffectPrefix, StringComparison.Ordinal)) return null;

        var core = effect[EffectPrefix.Length..];

        for (var at = core.LastIndexOf('_'); at > 0; at = core.LastIndexOf('_', at - 1))
        {
            if (_abilityNames.Contains(AbilityPrefix + core[..at])) return AbilityPrefix + core[..at];
        }

        return null;
    }

    private string? NameOf(string name, UObject asset) =>
        Display.From((IPropertyHolder?)Presentation.Find(name)?.Row ?? EffectUiData.Find(asset), asset).Name;

    public int ModifiersFromSetByCaller { get; private set; }

    /// <summary>
    /// A declared modifier taking its value from a set-by-caller tag has the value its applying ability assigns. Topaz
    /// Winds assigns <c>SetByCaller.CooldownRecovery</c> from a row at each rank.
    /// </summary>
    private Entity WithAssignedModifiers(Entity entity, UObject? cdo, TagRecord tag)
    {
        if (cdo is null || entity.Modifiers is not { Count: > 0 } modifiers) return entity;
        if (!tag.Table.Equals(EffectTable, StringComparison.OrdinalIgnoreCase)) return entity;

        var slots = EffectModifiers.Uses(cdo, _mappings).Where(slot => !slot.Executed).ToArray();
        if (!slots.Any(slot => slot.SetByCallerTag is not null)) return entity;

        var applier = Owners.ApplierOf(tag.Name);
        if (applier is null or AbilityOwners.Contested) return entity;
        if (LoadDefaultObject(FindAsset(applier)) is not { } ability) return entity;

        EffectModifier[] filled = [.. modifiers];

        for (var at = 0; at < Math.Min(slots.Length, filled.Length); at++)
        {
            if (slots[at] is not { SetByCallerTag: { } supplied } slot || filled[at].Attribute != slot.Attribute) continue;
            if (filled[at].Value is not null || filled[at].Coefficient is not null) continue;
            if (SetByCallerScalings.Assigned(ability, supplied, tag.Name, _constants, _provider) is not [var value, ..] ranks) continue;

            filled[at] = filled[at] with { Value = value, Ranks = ranks.Count > 1 ? ranks : null };
            ModifiersFromSetByCaller++;
        }

        return entity with { Modifiers = filled };
    }

    private const string PeriodicOnApplicationField = "bExecutePeriodicEffectOnApplication";

    /// <summary>
    /// The effect's periodic executions over its duration: one per whole period, and one on application unless the
    /// effect or a Blueprint parent sets <c>bExecutePeriodicEffectOnApplication</c> false. The engine's default is
    /// true. Entropic Burst executes 6 times over 9 seconds at 1.5 seconds, and its talent prints 246% for 0.41 a tick.
    /// An effect of the <c>HasDuration</c> policy alone has them: an <c>Instant</c> effect executes once for each
    /// application, so a duration and a period on its record are rows of the ability or the actor applying it.
    /// </summary>
    private Entity WithTicks(Entity entity, UObject? cdo, TagRecord tag)
    {
        if (cdo is null || !tag.Table.Equals(EffectTable, StringComparison.OrdinalIgnoreCase)) return entity;
        if (entity.DurationPolicy != DurationPolicies.HasDuration) return entity;
        if (entity is not { Duration: > 0 and var duration, Period: > 0 and var period }) return entity;

        var onApplication = ClassDefaults.Inherited(cdo, PeriodicOnApplicationField, _provider)?.GenericValue is not false;
        var ticks = (int)Math.Floor(duration / period + 1e-9) + (onApplication ? 1 : 0);

        return ticks > 0
            ? entity with
            {
                Ticks = ticks,
                FieldSources = FieldSources.Set(
                    entity.FieldSources,
                    nameof(Entity.Ticks),
                    FieldSources.Joined(
                        ResourceGains.RowProduct,
                        FieldSources.Get(entity.FieldSources, nameof(Entity.Duration)),
                        FieldSources.Get(entity.FieldSources, nameof(Entity.Period)))),
            }
            : entity;
    }

    private Entity WithSetByCallerScaling(Entity entity, UObject? cdo, TagRecord tag)
    {
        if (cdo is null || !tag.Table.Equals(AbilityTable, StringComparison.OrdinalIgnoreCase)) return entity;

        var scaling = SetByCallerScalings.Of(cdo, _constants, _provider, HeroAttributes.For, Owners.HeroesOf(tag.Name));

        return scaling.Count == 0 ? entity : entity with { SetByCallerScaling = scaling };
    }

    private Entity WithCreature(Entity entity, TagRecord tag, UObject? cdo)
    {
        var attributes = cdo is null
            ? null
            : PropertyWalk.GetString(cdo, CharacterIdField) is { } characterId
                ? CreatureStats.For(characterId)
                : null;

        var slots = Owners.SlotsOf(tag.Name);

        var found = Locations.For(tag.Name)
            .Select(level => Dungeons.Find(level) is { } dungeon && FindTag(TypeResolver.LevelTable, level) is { } row
                ? new IconSource(TypeResolver.LevelTable, row.NetId, dungeon.DisplayName)
                : null)
            .OfType<IconSource>()
            .ToArray();

        return entity with
        {
            Rank = cdo is null
                ? null
                : Ranked(PropertyWalk.AsTags(ClassDefaults.Inherited(cdo, CharacterTagsField, _provider)?.GenericValue)),
            Health = attributes?.Health,
            Armor = attributes?.Armor,
            Resist = attributes?.Resist,
            KillScore = attributes?.KillScore,
            SpiritPoints = attributes?.SpiritPoints,
            CountsTowardScore = cdo is not null &&
                ClassDefaults.Inherited(cdo, CountsTowardScoreField, _provider)?.GenericValue is false
                ? false
                : null,
            Intellect = attributes?.Intellect,
            Strength = attributes?.Strength,
            Agility = attributes?.Agility,
            CritChance = attributes?.CritChance,
            CritMultiplier = attributes?.CritMultiplier,
            Haste = attributes?.Haste,
            AttackSpeed = attributes?.AttackSpeed,
            Abilities = Empty(Sourced(slots.Where(slot => !slot.Passive))),
            Passives = Empty(Sourced(slots.Where(slot => slot.Passive))),
            Phases = Empty(Owners.PhasesOf(tag.Name)
                .Select(phase => new CreaturePhase(DocumentProjection.Spaced(phase.Phase), phase.Tag, phase.Type))
                .ToArray()),
            FoundIn = Empty(found),
        };
    }

    private IReadOnlyList<PhaseAbility> Sourced(IEnumerable<CreatureSlot> slots)
    {
        var held = new List<PhaseAbility>();

        foreach (var slot in slots)
        {
            var source = Owned(slot.Ability, AbilityTable)
                ?? Owned(slot.Ability, EffectTable)
                ?? Owned(slot.Ability, TalentTrees.AugmentationTable);

            if (source is null) continue;

            held.Add(new PhaseAbility(source, DocumentProjection.Spaced(slot.Phase), slot.Shown)
            {
                Priority = slot.Timing?.Priority,
                Activation = slot.Timing?.Activation,
                DifficultyUnlocked = slot.Timing?.DifficultyUnlocked,
                RequiredPinnacleTier = slot.Timing?.RequiredPinnacleTier,
                Interruptible = slot.Timing?.Interruptible,
                ActivationTag = slot.Timing?.ActivationTag,
                EnabledByDefault = slot.Timing?.EnabledByDefault,
                PreserveCooldownBetweenPhases = slot.Timing?.PreserveCooldownBetweenPhases,
                InitialCooldown = slot.Timing?.InitialCooldown,
                Cooldown = slot.Timing?.Cooldown,
                InterruptCooldown = slot.Timing?.InterruptCooldown,
                CCCooldown = slot.Timing?.CCCooldown,
                PostAbilityPadding = slot.Timing?.PostAbilityPadding,
            });
        }

        return held;
    }

    private static CreatureRank? Ranked(IReadOnlyList<string>? tags)
    {
        foreach (var (tag, rank) in Ranks)
        {
            if (tags?.Contains(tag, StringComparer.OrdinalIgnoreCase) is true) return rank;
        }

        return null;
    }

    private static readonly (string Tag, CreatureRank Rank)[] Ranks =
    [
        ("ActorTypeTags.Boss", CreatureRank.Boss),
        ("ActorTypeTags.Elite", CreatureRank.Elite),
        ("ActorTypeTags.FriendlyNPC", CreatureRank.Friendly),
        ("ActorTypeTags.Enemy", CreatureRank.Enemy),
    ];

    private Entity WithDungeon(Entity entity, Dungeon dungeon, IconWriter? icons)
    {
        var layout = Layouts.For(dungeon.Tag);

        return entity with
        {
            DisplayName = entity.DisplayName ?? dungeon.DisplayName,
            Description = entity.Description ?? dungeon.Description,
            Icon = entity.Icon ?? IconName(dungeon.BannerPath, icons),
            Background = IconName(dungeon.BackgroundPath, icons),
            MaxPlayers = dungeon.MaxPlayers,
            QualifierTime = dungeon.QualifierTime,
            RequiredScore = dungeon.RequiredScore,
            MinimumHeroRank = dungeon.MinimumHeroRank,
            LevelType = dungeon.LevelType,
            SeasonalPinnacle = dungeon.SeasonalPinnacle,
            AvailableForCasual = dungeon.AvailableForCasual,
            EnabledInGame = Playable(dungeon) ? entity.EnabledInGame : false,
            Difficulties = DungeonDifficulties.For(dungeon.Tag),
            EternalDungeons = Empty([.. DungeonDifficulties.Rows(dungeon.Tag).Select(Listed)]),
            LeagueDifficulties = Empty(LeaguesReaching(dungeon)),
            Floors = layout is null
                ? null
                : Empty([.. layout.Floors.Select(floor => new DungeonFloor(
                    floor.Name, IconName(floor.MapPath, icons), floor.Center, floor.Extent))]),
            Placements = layout is null
                ? null
                : Empty([.. layout.Placements.Select(placed => Owned(placed.Creature, CreatureTable) is { } creature
                        ? new PlacedCreature(creature, placed.Position)
                        {
                            Floor = placed.Floor,
                            MapX = placed.MapX,
                            MapY = placed.MapY,
                            Patrol = placed.Patrol,
                        }
                        : null)
                    .OfType<PlacedCreature>()]),
            Patrols = layout is null ? null : Empty(layout.Patrols),
        };
    }

    private Entity WithHero(Entity entity, HeroProfile hero, IconWriter? icons)
    {
        return entity with
        {
            DisplayName = entity.DisplayName ?? hero.ShippedName,
            PrimaryStat = hero.PrimaryStat,
            HeroColor = Settings.Hero(hero.ShippedName)?.Color,
            HeroTitle = hero.Title,
            Biography = hero.Biography,
            Playstyle = hero.Playstyle,
            SpiritAbility = hero.SpiritAbility,
            Role = hero.Role,
            RoleIcon = IconName(hero.RoleIconPath, icons),
            RoleOrdinal = hero.RoleOrdinal,
            OverallDifficulty = hero.OverallDifficulty,
            OverallDifficultyStars = hero.OverallDifficultyStars,
            Offense = hero.Offense,
            Defense = hero.Defense,
            Control = hero.Control,
            BaseAttributes = HeroAttributes.For(hero.Codename),
            Icon = entity.Icon ?? IconName(hero.PortraitPath, icons),
        };
    }

    private Entity WithModifier(Entity entity, Modifier modifier, IconWriter? icons) => entity with
    {
        DisplayName = entity.DisplayName ?? modifier.DisplayName,
        Description = entity.Description ?? modifier.Description,
        Icon = entity.Icon ?? IconName(modifier.IconPath, icons),
        Placeholders = entity.Placeholders ?? ModifierPlaceholders(modifier),
        MinimumHeroRank = modifier.MinimumHeroRank,
        ReachedEffects = ActorReferences(modifier.ActorPath, _effectNames),
        GrantedAbilityNames = ActorReferences(modifier.ActorPath, _abilityNames),
    };

    /// <summary>The names in <paramref name="wanted"/> the modifier actor's properties and graph reference.</summary>
    private IReadOnlyList<string>? ActorReferences(string? actorPath, IReadOnlySet<string> wanted) =>
        actorPath is null
            ? null
            : Empty([.. AppliedEffects.Find(_provider, actorPath, wanted, new Dictionary<string, string>()).Select(found => found.Name)]);

    private Dictionary<string, Placeholder>? ModifierPlaceholders(Modifier modifier)
    {
        if (modifier.Row is null) return null;

        var resolved = DescriptionTokens.Align(
            DescriptionTokens.Resolve(
                modifier.Row,
                _provider,
                _constants,
                _presets,
                null,
                null,
                _unbindableSpreadRows,
                Heroes,
                attributeModifierAlone: true),
            modifier.Description);

        foreach (var (name, placeholder) in resolved.ToArray())
        {
            if (Magnitudes.Of(placeholder, null) is { } magnitude) resolved[name] = magnitude;
            else if (placeholder.Constants is { } constants && Single(constants) is { } value)
            {
                resolved[name] = placeholder with
                {
                    Value = value,
                    Format = placeholder.Token?.InvertValue is true ? Reductions.Format : null,
                };
            }
        }

        return resolved.Count == 0 ? null : resolved;
    }

    private IReadOnlyList<IconSource> Granting(string augmentation) =>
        [.. Owners.GrantedBy(augmentation)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(named => Owned(named, AbilityTable) ?? Owned(named, EffectTable))
            .OfType<IconSource>()];

    /// <summary>
    /// The effect or ability with the id of the combat log line of the effect's hit, by the resolver of
    /// <c>CRCombatLogAbilityEffectData</c> (shipping exe 26320967, 0x145285FC0). The hit's instigating ability is the
    /// ability applying the effect, or applying the effect linking it. Null where the effect's own members leave the
    /// id to an ability and no ability applies the effect.
    /// </summary>
    private IconSource? LoggedUnder(TagRecord tag, CombatLogIds.EffectMembers members, string durationPolicy)
    {
        var self = new IconSource(EffectTable, tag.NetId, tag.Name);
        var ability = LoggedAbility(InstigatingAbility(tag.Name));

        if (members.OwnId(durationPolicy, ability is not null && IsAutoAttack(ability))) return self;
        if (ability is null) return null;

        return CombatLogIds.Names(Presentation.DataName(ability)) ? Owned(ability, AbilityTable) : self;
    }

    private string? InstigatingAbility(string effect)
    {
        var name = effect;

        for (var depth = 0; depth < MaxLinkDepth; depth++)
        {
            if (Owners.ApplierOf(name) is { } ability) return ability;
            if (Owners.LinkParentOf(name) is not { Length: > 0 } parent) return null;

            name = parent;
        }

        return null;
    }

    /// <summary>The ability the log has in the ability's place: its <c>LogAsADifferentAbility</c> where it has one.</summary>
    private string? LoggedAbility(string? ability) =>
        ability is not null && LoadDefaultObject(FindAsset(ability)) is { } cdo
            ? CombatLogIds.LogAsADifferentAbility(cdo, _provider) ?? ability
            : ability;

    private bool IsAutoAttack(string ability) =>
        LoadDefaultObject(FindAsset(ability)) is { } cdo &&
        AbilityTaskReads.AbilityTags(cdo, _provider).Any(CombatLogIds.AutoAttackTags.Contains);

    private IconSource? Owned(string? named, string table)
    {
        if (named is null or AbilityOwners.Contested) return null;
        if (FindTag(table, named) is not { } tag) return null;

        return new IconSource(table, tag.NetId, named);
    }

    private static bool IsDynamicDefinition(FAssetData? asset) =>
        asset?.AssetClass.Text.Equals(DynamicDefinitionClass, StringComparison.OrdinalIgnoreCase) is true;

    private Entity WithProvenance(Entity entity, TagRecord tag, FAssetData? asset, UObject? cdo)
    {
        var carried = Sources.Fixed(tag.Name, out var granted);

        if (carried.Count > 0) return entity with { Sources = [.. carried], ItemLevel = granted };

        if (cdo is null) return entity;
        if (!IsDynamicDefinition(asset)) return entity;

        var tiers = DynamicVisuals.Tiers(cdo);
        var top = _rarities.Tiers.Max();

        var listed = DropsIn(cdo);
        var rotating = listed.Where(InRotation).ToArray();

        IReadOnlyList<ItemSource> dropped = listed.Count > 0 && rotating.Length == 0
            ? []
            : Sources.Dropped(rotating, level => FindTag(TypeResolver.LevelTable, level)?.NetId);

        return entity with
        {
            Sources = Empty([.. dropped, .. Challenges.ForItem(tag.Name)]),
            ItemLevel = Sources.DropLevel(tiers.Count > 0 && tiers.All(tier => tier == top)),
        };
    }

    private EternalDungeon Listed(EternalDungeonRow row) => new(row.Key, row.Difficulty)
    {
        ActiveModifiers = Empty(
        [
            .. row.ActiveModifiers.Select(modifier => FindTag(ModifierInfo.Table, modifier) is { } tag
                ? new EntityReference(EntityType.DungeonAffix, tag.NetId, Modifiers.ForTag(modifier)?.DisplayName)
                : throw new InvalidOperationException(
                    $"{DungeonDifficulties.RowStructure} row {row.Key} names the modifier {modifier}, and the " +
                    $"{ModifierInfo.Table} tag table has no such tag.")),
        ]),
    };

    private List<LeagueDifficulties> LeaguesReaching(Dungeon dungeon)
    {
        var reaching = new List<LeagueDifficulties>();

        if (!dungeon.EnabledInGame) return reaching;

        foreach (var league in Leagues.All)
        {
            IReadOnlyList<int> difficulties = league.Kind switch
            {
                LeagueKind.Eternal =>
                    [.. (DungeonDifficulties.For(dungeon.Tag) ?? []).Where(league.Difficulties.Contains)],
                LeagueKind.Pinnacle when dungeon.SeasonalPinnacle is true => Leagues.Buckets(league),
                LeagueKind.Casual when dungeon.AvailableForCasual is true => league.Difficulties,
                _ => [],
            };

            if (difficulties.Count > 0) reaching.Add(new LeagueDifficulties(league.Tag, difficulties));
        }

        return reaching;
    }

    private bool Playable(Dungeon dungeon) =>
        dungeon.EnabledInGame &&
        (dungeon.LevelType is not (DungeonLevelType or AdventureLevelType) ||
         dungeon.SeasonalPinnacle is true ||
         InRotation(dungeon.Tag));

    private bool InRotation(string levelTag) =>
        Dungeons.Find(levelTag)?.AvailableForCasual is true || DungeonDifficulties.For(levelTag) is { Count: > 0 };

    private static IReadOnlyList<string> DropsIn(UObject definition) =>
        PropertyWalk.Get(definition, SpecificDungeonsField)?.GenericValue is UScriptArray listed
            ? [.. listed.Properties.Select(entry => PropertyWalk.AsString(entry?.GenericValue)).OfType<string>()]
            : [];

    private Entity WithFixedItem(Entity entity, HeroItem item, IconWriter? icons)
    {
        var texture = entity.Icon is null ? item.IconPath : null;

        return entity with
        {
            DisplayName = entity.DisplayName ?? item.DisplayName,
            Slot = item.Slot ?? entity.Slot,
            ArmorType = item.ArmorType,
            EnabledInGame = item.EnabledInGame ? entity.EnabledInGame : false,
            Stats = entity.Stats ?? Empty(item.Stats),
            UniqueEquipped = item.UniqueEquipped ? true : entity.UniqueEquipped,
            Rarities = entity.Rarities ?? (item.Rarity is { } rarity ? [rarity] : null),
            Heroes = Empty([.. item.Heroes.Select(hero => Heroes.Shipped(hero) ?? hero)]),
            Icon = entity.Icon ?? IconName(texture, icons, item.Rarity),
            IconByRarity = entity.IconByRarity ?? TextureByRarity(texture, icons),
        };
    }

    private static Entity WithTalent(Entity entity, Talent talent, IconWriter? icons) => entity with
    {
        DisplayName = talent.DisplayName ?? entity.DisplayName,
        Description = talent.Description ?? entity.Description,
        Placeholders = talent.Placeholders is { } bound ? Overlaid(entity.Placeholders, bound) : entity.Placeholders,
        Icon = IconName(talent.IconPath, icons) ?? entity.Icon,
        Heroes = [talent.HeroName],
        TalentSlot = talent.Slot,
        TalentSlotId = talent.SlotId,
        TalentRow = talent.Row,
        TalentColumn = talent.Column,
        TalentCost = talent.Cost,
    };

    private static IReadOnlyDictionary<string, Placeholder> Overlaid(
        IReadOnlyDictionary<string, Placeholder>? declared, IReadOnlyDictionary<string, Placeholder> bound)
    {
        var placeholders = new Dictionary<string, Placeholder>(StringComparer.Ordinal);

        foreach (var (key, placeholder) in declared ?? bound) placeholders[key] = placeholder;
        foreach (var (key, placeholder) in bound) placeholders[key] = placeholder;

        return placeholders;
    }

    private Entity WithGrantorText(
        Entity entity, string name, string? description, string? iconPath, IconWriter? icons) => entity with
    {
        DisplayName = entity.DisplayName ?? name,
        Description = entity.Description ?? description,
        Icon = entity.Icon ?? IconName(iconPath, icons),
    };

    private Entity Body(
        UObject? cdo,
        string? assetName,
        Display display,
        IPropertyHolder? tokenSource,
        IconWriter? icons)
    {
        var bindings = cdo is null ? [] : CurveBindings.Collect(cdo, _constants);

        var custom = cdo is null ? CustomMagnitudes.None : MagnitudeCalculations.Of(cdo, _provider, _constants);
        if (custom.Duration is { } computedDuration) bindings.Insert(0, computedDuration);

        if (cdo is not null) bindings.InsertRange(0, TooltipPayload.Bindings(cdo, _constants));

        var tuning = TuningNamespace.For(assetName, _constants);
        var costing = false;
        var others = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (tuning is null && TuningNamespace.FromBindings(bindings, _constants) is { } shared)
        {
            tuning = shared;
            costing = cdo is not null && ClassDefaults.NativeParent(cdo, _provider) == CostEffectClass;
            NamespaceFromBindings++;

            if (cdo is not null && assetName is not null && _abilityNames.Contains(assetName))
            {
                if (_ownNamespaces.Contains(shared)) others.UnionWith(_boundRows);
                else if (!shared.Split('.')[^1].Equals(assetName.Split('_')[^1], StringComparison.OrdinalIgnoreCase))
                {
                    others.UnionWith(_timingRows.Where(row => Numbers.Field(row[(row.LastIndexOf('.') + 1)..]) is Numbers.Duration or Numbers.Period));
                }

                others.ExceptWith(ReachedRows(cdo));
            }
        }

        if (cdo is not null)
        {
            var unread = bindings.Where(binding => UnreadVariables.Holds(cdo, RowSinks.Head(binding.Property))).ToArray();
            bindings.RemoveAll(unread.Contains);

            // A row a read property of the asset also binds is the asset's, whichever property names it.
            bindings.AddRange(unread.Where(binding => bindings.Any(read => read.RowName == binding.RowName && read.RowName != "None")).ToArray());
        }

        var tokenHolder = tokenSource ?? cdo;

        var placeholders = tokenHolder is null
            ? []
            : DescriptionTokens.Align(
                DescriptionTokens.Resolve(
                    tokenHolder, _provider, _constants, _presets, tuning, assetName, _unbindableSpreadRows, Heroes),
                display.Description);

        if (display.Description is { } written &&
            DescriptionTokens.Tokens(written).Any(token => !placeholders.ContainsKey(token)) &&
            AugmentationRows.ForDynamicText(written) is { } trait)
        {
            display = display with { Description = trait.Description };
            placeholders.Clear();

            foreach (var token in DescriptionTokens.Tokens(trait.Description))
            {
                if (trait.Placeholders?.GetValueOrDefault(token) is { } placeholder) placeholders[token] = placeholder;
            }
        }

        var split = Numbers.Split(bindings, tuning);
        var scaling = new SortedSet<string>(StringComparer.Ordinal);

        var bands = new EffectSpreads();

        var ownBand = cdo is null ? null : _presets.Own(cdo, _constants, _unbindableSpreadRows);

        var appliedDurations = new List<CurveBinding>();

        var boundByEffect = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        var carried = cdo is null ? null : TagNames.Split(cdo);
        var tested = new SortedSet<string>(StringComparer.Ordinal);
        var added = new SortedSet<string>(StringComparer.Ordinal);
        var gated = new Dictionary<string, List<EffectModifier>>(StringComparer.Ordinal);
        var testerBindings = new List<CurveBinding>(bindings);
        var declaredGates = new List<(string Prefix, string Tag)>(DeclaredGates(cdo));
        var gatedReads = new List<GatedRead>(TagGatedReads.Of(cdo));
        var effectBindings = new Dictionary<string, IReadOnlyList<CurveBinding>>(StringComparer.OrdinalIgnoreCase);
        var effectAdds = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var reachedEffects = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var uses = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        var supplied = new Dictionary<string, string>(StringComparer.Ordinal);
        var ownRows = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var foreign = new SortedSet<ForeignRead>(Comparer<ForeignRead>.Create((a, b) =>
            string.CompareOrdinal($"{a.Tag}|{a.Owner}|{a.Property}", $"{b.Tag}|{b.Owner}|{b.Property}")));

        if (cdo is not null)
        {
            foreach (var attribute in GameplayEffects.Captures(cdo) ?? []) scaling.Add(attribute);
            foreach (var attribute in custom.Captures) scaling.Add(attribute);

            Gate(cdo, tested, added, gated);
            Use(cdo, bindings, uses, foreign, supplied);

            foreach (var calculator in custom.Calculators)
            {
                Use(calculator, CurveBindings.Collect(calculator, _constants), uses, foreign, supplied);
            }

            ownRows.UnionWith(uses.Keys);

            var shown = tokenHolder is null ? null : DescriptionTokens.Effects(tokenHolder, assetName);

            foreach (var effect in Effects(cdo, tokenHolder is null ? null : DescriptionTokens.Objects(tokenHolder)))
            {
                Gate(effect.Default, tested, added, shown is null || Shown(effect.Default, shown) ? gated : null);
                Use(effect.Default, effect.Constants ?? [], uses, foreign, supplied);
                declaredGates.AddRange(DeclaredGates(effect.Default));
                testerBindings.AddRange(effect.Constants ?? []);
                gatedReads.AddRange(TagGatedReads.Of(effect.Default));

                if (effect.Default?.Class?.Name.Text is { } effectClass)
                {
                    var effectName = effectClass.EndsWith("_C", StringComparison.Ordinal) ? effectClass[..^2] : effectClass;

                    reachedEffects.Add(effectName);
                    effectBindings.TryAdd(effectName, effect.Constants ?? []);
                    effectAdds.TryAdd(effectName, [.. TagNames.Of(effect.Default).Added.Where(TagNames.IsTalent)]);
                }

                if (effect.Spread is { } band) bands.Add(effect.Constants ?? [], band, effect.SpreadOverridden);
                if (effect.Constants is null && effect.CapturedAttributes is null) continue;

                foreach (var attribute in effect.CapturedAttributes ?? []) scaling.Add(attribute);

                foreach (var binding in effect.Constants ?? [])
                {
                    Numbers.Add(split, binding, tuning);

                    if (binding is { Values: null, Value: { } bound }) boundByEffect[binding.RowName] = bound;

                    if (binding is { Computed: true, Value: not null }) appliedDurations.Add(binding);
                }
            }

            foreach (var row in bands.Contested) _contestedBands.Add(row);
        }

        var claimed = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var placeholder in placeholders.Values)
        {
            foreach (var attribute in placeholder.ScalesOff ?? []) scaling.Add(attribute);

            foreach (var key in placeholder.Constants?.Keys ?? [])
            {
                if (split.Rest.Remove(key, out var value)) claimed[key] = value;
            }
        }

        var superseding = appliedDurations.Where(binding => Supersedes(binding, tuning)).ToArray();
        var supersedes = superseding
            .Select(binding => binding.Value!.Value)
            .Distinct()
            .ToArray();

        if (supersedes.Length == 1 && !split.ByName.ContainsKey(Numbers.Duration))
        {
            split.ByName[Numbers.Duration] = supersedes[0];
            split.Won[Numbers.Duration] = superseding[0];
        }

        FieldSource? costSource = null;

        if (AbilityCosts.Of(cdo, _provider, _constants, tuning, SpentFrom(assetName)) is { } cost &&
            !split.ByName.ContainsKey(Numbers.Cost))
        {
            split.ByName[Numbers.Cost] = cost.Amount;
            costSource = cost.Source;
            if (cost.ReadsPool) _pooledCosts.Add(cdo!);
        }

        if (!costing) Supplement(split, tuning, boundByEffect, others);

        var sources = split.Won
            .Where(won => won.Key != Numbers.Cost && FieldSources.Of(won.Value) is not null)
            .ToDictionary(won => won.Key, won => FieldSources.Of(won.Value)!, StringComparer.Ordinal);

        if (costSource is not null) sources[Numbers.Cost] = costSource;

        var grantedTags = cdo is null ? [] : PropertyWalk.GetTags(cdo, GrantedTagsField) ?? [];
        foreach (var tag in grantedTags) SupplementTalent(split, tag);

        var tagRows = grantedTags
            .Concat(added)
            .Select(tag => TuningNamespace.ForTalentTag(tag, _constants))
            .OfType<string>()
            .SelectMany(scope => _constants.AllUnder(scope).Select(record => record.Key))
            .ToArray();

        var charges = Charged(cdo);

        var globalCooldown = cdo is null ? null : _globalCooldowns.Of(cdo, assetName);
        var (declaredCooldown, cooldownSource) = Cooldown(cdo, charges, split);
        var cooldown = Shown(declaredCooldown, globalCooldown);
        var timing = cdo is null || cooldown is null ? null : _cooldowns.Of(cdo, charges.Charges);
        var category = Categories.Of(cdo);

        var detail = display.Detail.Where(line => line != display.Description).ToArray();
        var (baseline, talents) = Numbers.SplitTalents(split.Rest);
        var beside = Beside(split.Rows, tuning, baseline);

        var magnitudes = EffectModifiers.Of(cdo, _provider, _constants, _mappings, CapturedBy(assetName));
        ModifiersRead += magnitudes.Modifiers.Count;

        foreach (var (name, fields) in magnitudes.Talents)
        {
            if (!talents.TryGetValue(name, out var varied)) talents[name] = varied = new(StringComparer.Ordinal);

            foreach (var (field, value) in fields) varied[field] = value;
        }

        var reachable = Rejoined(baseline, claimed, split.Promoted);
        var taken = new HashSet<string>(claimed.Keys, StringComparer.Ordinal);

        var declared = cdo is null ? DynamicTextFloatBody.Empty : DynamicTextFloats.Of(cdo);
        var printed = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);

        foreach (var name in placeholders.Keys.ToArray())
        {
            var placeholder = placeholders[name];
            if (placeholder.FromTable)
            {
                if (placeholder.Token?.TableRow is { } tableRow && TagRequirements.ForRow(tableRow) is { } sentence)
                {
                    display = display with
                    {
                        Description = display.Description?.Replace($"{{{name}}}", sentence, StringComparison.Ordinal),
                    };
                    placeholders.Remove(name);
                }

                continue;
            }

            if (placeholder.Value is not null) continue;

            if (Magnitudes.Of(placeholder, cdo) is { } magnitude)
            {
                foreach (var key in placeholder.Constants?.Keys ?? []) Printed(printed, name, key);

                placeholders[name] = magnitude;
                StatedByToken++;
                continue;
            }

            var own = placeholder.Constants is not null;

            foreach (var key in placeholder.Constants?.Keys ?? []) Printed(printed, name, key);
            var source = placeholder.Constants ?? reachable;

            var spent = new List<string>();

            if (Declared(placeholder, cdo, declared, bindings, spent) is { } bound)
            {
                foreach (var row in spent)
                {
                    taken.Add(TuningNamespace.Relative(row, tuning));
                    Printed(printed, name, row);
                }

                placeholders[name] = bound;
                DeclaredByBlueprint++;
                continue;
            }

            if (cdo is not null &&
                placeholder is { FromOwnConstants: true, DynamicTextFloatIdentifier: { } identifier } &&
                MappedTextFloats.Read(cdo, identifier, _constants) is [var first, ..] mapped)
            {
                placeholders[name] = placeholder with { Value = first, Ranks = mapped.Count > 1 ? mapped : null };
                DeclaredByBlueprint++;
                continue;
            }

            if (Foreign(placeholder, assetName, cdo) is { } answered)
            {
                placeholders[name] = answered;
                AnsweredByOtherAbility++;
                continue;
            }

            if (NativeTokenRows.Value(assetName, name, _constants) is { } linked)
            {
                placeholders[name] = placeholder with { Value = linked };
                StatedByNativeLink++;
                continue;
            }

            var wanted = placeholder.Quantity switch
            {
                TokenQuantity.Period => Numbers.Period,
                TokenQuantity.Duration => Numbers.Duration,
                _ => null,
            };

            var tickrate = placeholder.Quantity == TokenQuantity.Period ? true : (bool?)null;

            if (wanted is null)
            {
                if (!placeholder.FromCalculationClass &&
                    Coefficients.From(source, own ? null : taken, placeholder.ScalesOff) is { } resolved)
                {
                    taken.Add(resolved.Key);
                    Printed(printed, name, resolved.Key);

                    if (placeholder is { Percent: true, Token.Type: TokenMagnitudes.Magnitude })
                    {
                        placeholders[name] = placeholder with { Value = resolved.Value };
                        continue;
                    }

                    placeholders[name] = placeholder with
                    {
                        Attribute = resolved.Attribute,
                        Coefficient = resolved.Value,
                        Spread = Band(
                            resolved.Key,
                            tuning,
                            bands,
                            ownBand,
                            placeholder.PresetSpread is { } tokenBand
                                ? new EffectBand(tokenBand, placeholder.PresetSpreadOverridden)
                                : null),
                    };
                    continue;
                }
            }
            else if (!own && Numbers.SingleField(reachable, split.Own, taken, wanted) is { } row)
            {
                taken.Add(row.Key);
                Printed(printed, name, row.Key);
                placeholders[name] = placeholder with { Value = row.Value, Tickrate = tickrate };
                continue;
            }
            else if (placeholder.FromOwnConstants is true && Numbers.Own(split, wanted) is { } reading)
            {
                placeholders[name] = placeholder with { Value = reading, Tickrate = tickrate };
                NamedByToken++;
                continue;
            }

            if (placeholder.Constants is { } selected && Single(selected) is { } value)
            {
                placeholders[name] = placeholder with { Value = value, Tickrate = tickrate };
            }
            else if (placeholder is { Token.ShowAllLevels: true, Constants: { } ranked } &&
                     EveryRank(ranked) is [var lowest, ..] every)
            {
                placeholders[name] = placeholder with { Value = lowest, Ranks = every };
                StatedAtEveryRank++;
            }
        }

        foreach (var name in placeholders.Keys.ToArray())
        {
            if (!Reductions.Prints(placeholders[name], magnitudes.Modifiers, _multiplyingOps)) continue;

            placeholders[name] = placeholders[name] with { Format = Reductions.Format };
            PrintedAsReduction++;
        }

        var undeclared = DescriptionTokens.Tokens(display.Description ?? string.Empty)
            .Where(written => !placeholders.ContainsKey(written))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (undeclared is [var only] && SingleMagnitude(magnitudes.Modifiers) is { } stated)
        {
            placeholders[only] = new Placeholder { Value = stated };
            SynthesizedFromModifier++;
        }

        foreach (var (_, held) in uses)
        {
            foreach (var use in held.ToArray())
            {
                if (!use.StartsWith(RowSinks.SinkUse, StringComparison.Ordinal)) continue;

                foreach (var (tag, assigned) in supplied)
                {
                    if (use.Contains($"[{tag}]", StringComparison.Ordinal)) held.Add(assigned);
                }
            }
        }

        var candidates = split.Rows
            .Concat(tagRows)
            .Concat(tuning is null ? [] : _constants.AllUnder(tuning).Select(record => record.Key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (var (token, keys) in printed)
        {
            if (!placeholders.TryGetValue(token, out var shown)) continue;

            var flags = RowSinks.PrintedUse + Flags(shown);

            foreach (var key in keys)
            {
                foreach (var row in candidates)
                {
                    if (!row.Equals(key, StringComparison.OrdinalIgnoreCase) &&
                        !row.EndsWith("." + key, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!uses.TryGetValue(row, out var held)) uses[row] = held = new(StringComparer.Ordinal);
                    held.Add(flags);
                }
            }
        }

        var described = DescriptionTokens.Renamed(placeholders, display.Description, Heroes);

        var (maxTargets, maxTargetsSource) = Falloffs.MaxTargets(cdo);
        var (maxStacks, maxStacksSource) = MaxStacks(cdo);
        var (statedDuration, statedDurationSource) = StatedDuration(cdo);

        if (cooldownSource is not null) sources[Numbers.Cooldown] = cooldownSource; else sources.Remove(Numbers.Cooldown);
        if (globalCooldown?.Source is { } globalSource) sources[FieldSources.Key(nameof(Entity.GlobalCooldown))] = globalSource;
        if (charges.Source is { } chargeSource) sources[FieldSources.Key(nameof(Entity.Charges))] = chargeSource;
        if (maxTargetsSource is not null) sources[FieldSources.Key(nameof(Entity.MaxTargets))] = maxTargetsSource;
        if (maxStacksSource is not null) sources[FieldSources.Key(nameof(Entity.MaxStacks))] = maxStacksSource;

        if (!split.ByName.ContainsKey(Numbers.Duration) && statedDurationSource is not null)
        {
            sources[Numbers.Duration] = statedDurationSource;
        }

        return new Entity
        {
            DisplayName = display.Name,
            Tags = cdo is null ? null : Empty(AbilityTypes(cdo)),
            Category = category,
            Description = described,
            DescriptionsByHero = tokenHolder is null
                ? null
                : DescriptionTokens.TableRows(tokenHolder).Select(DynamicText.ForRow).OfType<IReadOnlyDictionary<string, string>>().FirstOrDefault(),
            Detail = Empty(detail),
            Icon = IconName(display.Icon, icons),
            CastTime = Number(split, "castTime"),
            ChannelTime = Number(split, "channelTime"),
            ChannelTick = Number(split, "channelTick"),
            Cooldown = cooldown,
            GlobalCooldown = globalCooldown?.Duration,
            GlobalCooldownScalesWithHaste = globalCooldown?.ScalesWithHaste,
            Charges = charges.Charges,
            ChargesByLevelType = charges.ByLevelType,
            TargetCountFalloff = Falloffs.Of(cdo),
            StaggerDeltas = Deltas.Of(cdo),
            ExpertiseScaling = Empty(ExpertiseScalings.OfGraph(cdo)),
            MaxTargets = maxTargets,
            CooldownDurationScalesOff = timing?.DurationScalesOff,
            CooldownTimeRateScalesOff = timing?.TimeRateScalesOff,
            CooldownHasteGrantedBy = cdo is null || cooldown is null ? null : Empty(HasteGrantedBy(cdo, charges.Charges)),
            CooldownAccelerationGrantedBy = timing is null ? null : Empty(AccelerationGrantedBy(category)),
            Cost = Number(split, "cost"),
            Resource = display.Resource,
            Range = Number(split, "range"),
            MinRange = Number(split, "minRange"),
            Radius = Number(split, "radius"),
            Duration = Number(split, "duration") ?? statedDuration,
            DurationScaling = EffectModifiers.DurationScalingOf(cdo, _constants, _mappings),
            Period = Number(split, "period"),
            CastTimeScalesWithHaste = CastTimeScalesWithHaste(cdo) ? true : null,
            TickrateIgnoresHaste = cdo is not null && GameplayEffects.IgnoresHaste(cdo) ? true : null,
            CalculationModifiers = cdo is null ? null : Empty(CalculationModifiers.Of(cdo, _provider, _constants)),
            SetByCallerModifiers = cdo is null ? null : Empty(CalculationModifiers.SetByCallers(cdo, _provider)),
            ExecutionModifiers = cdo is null ? null : Empty(CalculationModifiers.Stated(cdo, _provider, _constants)),
            MaxStacks = maxStacks,
            Infinite = Infinite(cdo) ? true : null,
            ScalesOff = scaling.Count == 0 ? null : [.. scaling],
            Coefficients = Stated(reachable, split.Own, taken, tuning, bands, ownBand, [.. scaling]),
            Modifiers = magnitudes.Modifiers.Count == 0 ? null : magnitudes.Modifiers,
            DurationGates = magnitudes.DurationGates.Count == 0 ? null : magnitudes.DurationGates,
            DurationsByTag = magnitudes.DurationsByTag.Count == 0 ? null : magnitudes.DurationsByTag,
            Placeholders = placeholders.Count == 0 ? null : placeholders,
            AttributeCaps = placeholders.Values
                .Select(placeholder => placeholder.AttributeCap)
                .OfType<AttributeCap>()
                .DistinctBy(cap => (cap.Attribute, string.Join(',', cap.Values)))
                .ToArray() is { Length: > 0 } attributeCaps
                    ? attributeCaps
                    : null,
            Generates = Empty(Gains.Of(cdo, assetName)),
            Thresholds = Empty(_thresholds.Of(cdo)),
            ProcRolls = cdo is null ? null : Empty(Rolls.Of(cdo, cooldown)),
            Tuning = tuning,
            FieldSources = sources.Count == 0 ? null : sources,
            Declares = Empty(Bound(bindings)),
            Constants = baseline.Count + beside.Count == 0
                ? null
                : baseline.Concat(beside).ToDictionary(StringComparer.Ordinal),
            ConstantsByRank = Ranked(split.Rows),
            Talents = talents.Count == 0 ? null : Renamed(talents),
            TalentGates = cdo is null ? null : Empty(TalentGates(cdo, talents.Keys)),
            GrantedTags = Empty(grantedTags),
            Rows = Rows(split.Rows),
            TagRows = Rows(tagRows),
            NamespaceRows = tuning is null ? null : Rows(_constants.AllUnder(tuning).Select(record => record.Key)),
            TestedTags = tested.Count == 0 ? null : [.. tested],
            AddedTags = added.Count == 0 ? null : [.. added],
            HeldTags = carried is null ? null : Empty([.. carried.Held.Order(StringComparer.Ordinal)]),
            EffectAssetTags = carried is null ? null : Empty([.. carried.Asset.Order(StringComparer.Ordinal)]),
            AbilityTags = cdo is null ? null : Empty([.. PropertyWalk.GetTags(cdo, AbilityTagsField) ?? []]),
            OngoingTags = carried is null ? null : Empty([.. carried.Ongoing.Order(StringComparer.Ordinal)]),
            CooldownTags = cdo is null ? null : Empty([.. PropertyWalk.GetTags(cdo, CooldownTagsField) ?? []]),
            TriggerTags = Empty(AbilityLinks.Triggers(cdo)),
            SentEvents = Empty(AbilityLinks.Sent(cdo)),
            WaitedEvents = Empty(AbilityLinks.Waited(cdo)),
            UtilityAbilities = Empty(AbilityLinks.UtilityAbilities(cdo)),
            SpawnedActors = Empty(RowSinks.SpawnedActors(cdo)),
            BypassCostTags = Empty(AbilityLinks.Bypassed(cdo)),
            InstantTags = Empty(AbilityLinks.Instant(cdo)),
            LooseTags = Empty(AbilityLinks.Loose(cdo)),
            ProcEffects = AbilityLinks.ProcEffects(cdo) is { Count: > 0 } procs ? procs : null,
            ProcAssetTags = AbilityLinks.ProcAssetTags(cdo) is { Count: > 0 } marked ? marked : null,
            StackGrants = RowSinks.StackGrants(cdo) is { Count: > 0 } stacked
                ? [.. stacked.Select(grant => new StackGrant(grant.Effect, grant.Stacks, grant.Gates))]
                : null,
            CooldownTerms = Empty(CooldownTerms.Of(cdo, _provider, _constants)),
            Counts = custom.Calculators.Prepend(cdo).SelectMany(asset => CountReads.Of(asset))
                .GroupBy(entry => entry.Key, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().Value, StringComparer.Ordinal) is { Count: > 0 } counts
                ? counts
                : null,
            GrantedAbilityNames = Empty(AbilityLinks.GrantedAbilities(cdo)),
            ParentClassName = cdo is null ? null : ClassDefaults.ParentName(cdo),
            TimingEffects = cdo is null
                ? null
                : Empty([.. TimingEffectFields
                    .Select(field => PropertyWalk.AsString(ClassDefaults.Inherited(cdo, field, _provider)?.GenericValue))
                    .OfType<string>()
                    .Where(path => path.Contains('/'))
                    .Select(ClassName)]),

            GrantedEffects = cdo is null ? null : Empty([.. ClassPaths(cdo, GrantedEffectsField).Select(ClassName)]),
            TimeRates = cdo is null ? null : Empty(CooldownScaling.TimeRates(cdo, _constants)),
            GatedConstants = GatedConstants(tested, testerBindings, declaredGates, gatedReads, effectBindings),
            GatedAdds = GatedAdds(gatedReads, effectAdds),
            GatedEffects = GatedEffects(gatedReads, cdo),
            ReachedEffects = reachedEffects.Count == 0 ? null : [.. reachedEffects],
            GatedModifiers = gated.Count == 0
                ? null
                : gated.ToDictionary(
                    entry => entry.Key,
                    entry => (IReadOnlyList<EffectModifier>)entry.Value,
                    StringComparer.Ordinal),
            RowUses = uses.Count == 0
                ? null
                : uses.ToDictionary(
                    entry => entry.Key,
                    entry => (IReadOnlyList<string>)[.. entry.Value],
                    StringComparer.OrdinalIgnoreCase),
            ForeignReads = foreign.Count == 0 ? null : [.. foreign],
            OwnRows = ownRows.Count == 0 ? null : [.. ownRows],
            Replacements = AbilityReplacements.Of(cdo) is { Count: > 0 } replaced ? replaced : null,
        };
    }

    private static void Printed(Dictionary<string, SortedSet<string>> printed, string token, string key)
    {
        if (!printed.TryGetValue(token, out var keys)) printed[token] = keys = new(StringComparer.Ordinal);
        keys.Add(key);
    }

    private static string Flags(Placeholder placeholder) =>
        string.Join(
            ';',
            new[]
            {
                placeholder.Key ?? string.Empty,
                placeholder.Format is { } format ? $"format={format}" : null,
                placeholder.Percent is true ? "percent" : null,
                placeholder.Multiplies is true ? "multiplies" : null,
                placeholder.Unit is { } unit ? $"unit={unit}" : null,
                placeholder.Quantity != default ? $"quantity={placeholder.Quantity}" : null,
                placeholder.Attribute is { } attribute ? $"attribute={attribute}" : null,
                placeholder.Tickrate is true ? "tickrate" : null,
            }.OfType<string>());

    private void Use(
        UObject? asset,
        IReadOnlyList<CurveBinding> bindings,
        Dictionary<string, SortedSet<string>> uses,
        ISet<ForeignRead> foreign,
        Dictionary<string, string> supplied)
    {
        if (asset is null) return;

        var variables = RowSinks.Variables(asset);

        foreach (var binding in bindings)
        {
            if (binding.RowName.Equals("None", StringComparison.Ordinal)) continue;
            if (!uses.TryGetValue(binding.RowName, out var held)) uses[binding.RowName] = held = new(StringComparer.Ordinal);

            var declared = variables.Contains(RowSinks.Head(binding.Property));
            held.Add((declared ? RowSinks.VariableUse : RowSinks.PropertyUse) + binding.Property);
        }

        foreach (var slot in EffectModifiers.Uses(asset, _mappings))
        {
            var stated = $"{RowSinks.AttributeUse}{slot.Attribute}|{slot.Op}|{(slot.Executed ? RowSinks.Execution : RowSinks.Holder)}";
            if (slot.Required.Count > 0) stated += RowSinks.GateMark + string.Join(";", slot.Required);

            if (slot.SetByCallerTag is { } tag) supplied.TryAdd(tag, stated);
            if (slot.Row is not { } row) continue;
            if (!uses.TryGetValue(row, out var held)) uses[row] = held = new(StringComparer.Ordinal);

            held.Add(stated);
        }

        var sinks = RowSinks.Of(asset, LoadClassDefault);

        foreach (var (row, sunk) in RowSinks.Rows(sinks, bindings))
        {
            if (!uses.TryGetValue(row, out var held)) uses[row] = held = new(StringComparer.Ordinal);

            foreach (var sink in sunk) held.Add(RowSinks.SinkUse + sink);
        }

        var own = RowSinks.OwnerClass(asset.Class?.Name.Text);

        foreach (var sink in sinks)
        {
            if (sink.Owner is not { } owner || owner == own) continue;
            if (bindings.Any(binding => RowSinks.Binds(binding, sink.Property))) continue;

            foreach (var tag in sink.Gates.Where(gate => !gate.StartsWith(RowSinks.PerGate, StringComparison.Ordinal))) foreign.Add(new ForeignRead(tag, owner, sink.Property));
        }

        foreach (var read in TagGatedReads.Of(asset))
        {
            if (read is not { Owner: { } owner, Property: { } property }) continue;
            if (bindings.Any(binding => RowSinks.Binds(binding, property))) continue;

            foreign.Add(new ForeignRead(read.Tag, owner, property));
        }
    }

    private void Gate(
        UObject? asset, SortedSet<string> tested, SortedSet<string> added, Dictionary<string, List<EffectModifier>>? gated)
    {
        if (asset is null) return;

        var tags = TagNames.Of(asset);
        tested.UnionWith(tags.Named);
        added.UnionWith(tags.Added.Where(TagNames.IsTalent));

        if (gated is null) return;

        foreach (var (tag, modifiers) in EffectModifiers.Gated(asset, _provider, _constants, _mappings))
        {
            if (!gated.TryGetValue(tag, out var under)) gated[tag] = under = [];

            foreach (var modifier in modifiers)
            {
                if (!under.Contains(modifier)) under.Add(modifier);
            }
        }
    }

    private static bool Shown(UObject? effect, IReadOnlySet<string> shown) =>
        effect?.Class?.Name.Text is { } effectClass &&
        shown.Contains(effectClass.EndsWith("_C", StringComparison.Ordinal) ? effectClass[..^2] : effectClass);

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>? GatedConstants(
        IEnumerable<string> tested,
        IReadOnlyList<CurveBinding> bindings,
        IEnumerable<(string Prefix, string Tag)> declared,
        IEnumerable<GatedRead> reads,
        IReadOnlyDictionary<string, IReadOnlyList<CurveBinding>> effectBindings)
    {
        var gated = new Dictionary<string, SortedDictionary<string, double>>(StringComparer.Ordinal);
        var read = new HashSet<CurveBinding>();

        void Add(string tag, CurveBinding binding)
        {
            if (binding is not { Value: { } value, Values: null }) return;
            if (!gated.TryGetValue(tag, out var rows)) gated[tag] = rows = new(StringComparer.Ordinal);

            rows[binding.RowName] = value;
            read.Add(binding);
        }

        foreach (var gate in reads)
        {
            if (!TagNames.IsTalent(gate.Tag)) continue;

            if (gate.Property is { } property)
            {
                foreach (var binding in bindings)
                {
                    if (HeroNames.LastSegment(binding.Property).Equals(property, StringComparison.OrdinalIgnoreCase) ||
                        binding.Property.Equals(property, StringComparison.OrdinalIgnoreCase))
                    {
                        Add(gate.Tag, binding);
                    }
                }
            }

            if (gate.Effect is { } effect && effectBindings.TryGetValue(effect, out var applied))
            {
                foreach (var binding in applied) Add(gate.Tag, binding);
            }
        }

        var talents = tested
            .Where(tag => tag.StartsWith(TalentTagPrefix, StringComparison.Ordinal))
            .Select(tag => (Tag: tag, Talent: HeroNames.LastSegment(tag)))
            .OrderByDescending(entry => entry.Talent.Length)
            .ToArray();

        var prefixes = declared
            .Where(gate => gate.Prefix.Length > MinimumGatePrefix)
            .OrderByDescending(gate => gate.Prefix.Length)
            .ToArray();

        foreach (var binding in bindings)
        {
            if (read.Contains(binding)) continue;

            var property = Normalized(binding.Property);

            var tag = prefixes.FirstOrDefault(gate => property.StartsWith(gate.Prefix, StringComparison.Ordinal)).Tag
                ?? talents.FirstOrDefault(entry =>
                    property.Contains(entry.Talent, StringComparison.OrdinalIgnoreCase)).Tag;

            if (tag is not null) Add(tag, binding);
        }

        return gated.Count == 0
            ? null
            : gated.ToDictionary(
                entry => entry.Key,
                entry => (IReadOnlyDictionary<string, double>)entry.Value,
                StringComparer.Ordinal);
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>>? GatedAdds(
        IEnumerable<GatedRead> reads, IReadOnlyDictionary<string, string[]> effectAdds)
    {
        var adds = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);

        foreach (var gate in reads)
        {
            if (gate.Effect is not { } effect || !effectAdds.TryGetValue(effect, out var added) || added.Length == 0)
            {
                continue;
            }

            if (!adds.TryGetValue(gate.Tag, out var under)) adds[gate.Tag] = under = new(StringComparer.Ordinal);
            under.UnionWith(added);
        }

        return adds.Count == 0
            ? null
            : adds.ToDictionary(
                entry => entry.Key,
                entry => (IReadOnlyList<string>)[.. entry.Value],
                StringComparer.Ordinal);
    }

    private const string ConditionalEffectsField = "ConditionalGameplayEffects";
    private const string ConditionalEffectClassField = "EffectClass";
    private const string ConditionalSourceTagsField = "RequiredSourceTags";

    /// <summary>
    /// Effects the asset applies only behind a talent tag: a graph branch testing the tag, or a conditional effect
    /// requiring the tag on the source.
    /// </summary>
    private static IReadOnlyDictionary<string, IReadOnlyList<string>>? GatedEffects(
        IEnumerable<GatedRead> reads, UObject? cdo)
    {
        var effects = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);

        void Add(string tag, string effect)
        {
            if (!TagNames.IsTalent(tag)) return;

            if (!effects.TryGetValue(tag, out var under)) effects[tag] = under = new(StringComparer.OrdinalIgnoreCase);
            under.Add(effect);
        }

        foreach (var gate in reads)
        {
            if (gate.Effect is { } effect) Add(gate.Tag, effect);
        }

        var conditional = new Dictionary<string, (string? Effect, string[] Tags)>(StringComparer.Ordinal);

        foreach (var property in cdo is null ? [] : PropertyWalk.Walk(cdo))
        {
            if (!property.Path.StartsWith($"{ConditionalEffectsField}[", StringComparison.Ordinal)) continue;

            var close = property.Path.IndexOf(']');
            if (close < 0 || property.Path.Length <= close + 1) continue;

            var element = property.Path[..(close + 1)];
            var field = property.Path[(close + 2)..];
            var held = conditional.GetValueOrDefault(element);

            if (field == ConditionalEffectClassField && PropertyWalk.AsString(property.Value) is { } path)
            {
                conditional[element] = (ClassName(path), held.Tags ?? []);
            }
            else if (field == ConditionalSourceTagsField)
            {
                conditional[element] = (held.Effect, PropertyWalk.AsTags(property.Value) ?? []);
            }
        }

        foreach (var (effect, tags) in conditional.Values)
        {
            if (effect is null) continue;

            foreach (var tag in tags) Add(tag, effect);
        }

        return effects.Count == 0
            ? null
            : effects.ToDictionary(
                entry => entry.Key,
                entry => (IReadOnlyList<string>)[.. entry.Value],
                StringComparer.Ordinal);
    }

    private static IEnumerable<(string Prefix, string Tag)> DeclaredGates(UObject? asset)
    {
        if (asset is null) yield break;

        foreach (var property in PropertyWalk.Walk(asset))
        {
            if (!property.Name.EndsWith(TagSuffix, StringComparison.Ordinal)) continue;
            if (PropertyWalk.AsString(property.Value) is not { } tag) continue;
            if (!TagNames.IsTalent(tag)) continue;

            yield return (Normalized(property.Name[..^TagSuffix.Length]), tag);
        }
    }

    private static string Normalized(string property) =>
        property.Replace(" ", string.Empty).ToLowerInvariant();

    private IReadOnlyDictionary<string, double>? Rows(IEnumerable<string> reached)
    {
        var rows = new SortedDictionary<string, double>(StringComparer.Ordinal);

        foreach (var row in reached)
        {
            if (_constants.Lookup(row).Record is { Key: { } key, Value: { } value }) rows[key] = value;
        }

        return rows.Count == 0 ? null : rows;
    }

    private IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> Renamed(
        Dictionary<string, Dictionary<string, object?>> talents) =>
        talents.ToDictionary(
            talent => Heroes.Renamed(talent.Key),
            talent => (IReadOnlyDictionary<string, object?>)talent.Value.ToDictionary(
                field => Heroes.Renamed(field.Key), field => field.Value, StringComparer.Ordinal),
            StringComparer.Ordinal);

    private static bool Supersedes(CurveBinding binding, string? tuning)
    {
        if (tuning is null) return false;

        foreach (var row in binding.NamedRows ?? [])
        {
            var relative = TuningNamespace.Relative(row, tuning);
            if (relative.Length >= row.Length || relative.Contains('.')) continue;
            if (Numbers.Field(relative) == Numbers.Duration) return true;
        }

        return false;
    }

    /// <summary>
    /// The stack count cap of an effect with a <c>StackingType</c>, with its row. The count is the whole part of the
    /// row times its <c>Value</c>. Each member is from the nearest class of the effect's chain stating it. A cap of 0
    /// or less is no cap, and the effect then has no count here.
    /// </summary>
    private (int? Count, FieldSource? Source) MaxStacks(UObject? cdo)
    {
        if (cdo is null) return (null, null);

        if (EffectStacks.StackingType(cdo, _provider, _mappings) is null) return (null, null);

        var stack = ClassDefaults.Chain(cdo, _provider)
            .Select(holder => PropertyWalk.GetStruct(holder, "StackCountMax"))
            .FirstOrDefault(stated => stated is not null);

        if (stack is null) return (null, null);

        var value = PropertyWalk.AsNumber(PropertyWalk.Get(stack, "Value")?.GenericValue);
        var row = PropertyWalk.GetStruct(stack, "Curve") is { } curve
            ? PropertyWalk.GetString(curve, "RowName")
            : null;

        var read = row is { Length: > 0 } && !row.Equals("None", StringComparison.Ordinal) &&
                   _constants.Lookup(row).Record?.Value is { } resolved;

        var count = read
            ? (value ?? 1) * _constants.Lookup(row).Record!.Value!.Value
            : value;

        return count is >= 1 ? ((int)count, read ? FieldSources.Of(ResourceGains.RowProduct, [row]) : null) : (null, null);
    }

    /// <summary>
    /// The seconds a timed effect's duration magnitude states as a scalable float: a plain number, or a row. Murder of
    /// Crows lasts 12 seconds as a number, and Topaz Winds reads 15 from
    /// <c>Trait.GemCooldownRecoveryOnAbilityProc.Cooldown</c>. Any other magnitude kind has the scalable float at its
    /// default, so a magnitude holding more than the scalable float states no duration here.
    /// </summary>
    private (double? Seconds, FieldSource? Source) StatedDuration(UObject? cdo)
    {
        if (cdo is null ||
            PropertyWalk.GetString(cdo, "DurationPolicy")?.EndsWith("::HasDuration", StringComparison.Ordinal) != true ||
            PropertyWalk.GetStruct(cdo, DurationMagnitudeField) is not { } magnitude ||
            magnitude.Properties.Any(property => property.Name.Text != ScalableFloatMagnitudeField) ||
            PropertyWalk.GetStruct(magnitude, ScalableFloatMagnitudeField) is not { } scalable)
        {
            return (null, null);
        }

        return MagnitudeCalculations.Scalable(scalable, _constants) is > 0 and var seconds
            ? (Math.Round(seconds, 4), MagnitudeCalculations.Source(scalable, _constants))
            : (null, null);
    }

    private const string DurationMagnitudeField = "DurationMagnitude";
    private const string ScalableFloatMagnitudeField = "ScalableFloatMagnitude";

    private static bool Infinite(UObject? cdo) =>
        cdo is not null &&
        PropertyWalk.GetString(cdo, "DurationPolicy")?.EndsWith("::Infinite", StringComparison.Ordinal) == true;

    public int DeclaredByBlueprint { get; private set; }

    public int AnsweredByOtherAbility { get; private set; }

    /// <summary>
    /// A token naming another ability, read through that ability's <c>ResolveDynamicTextFloat</c>. Shield Slam's
    /// <c>{MaxToughness}</c> names <c>GA_Warmaster_ToughnessMonitor</c>, which returns Helena's
    /// <c>MaxResourcesSecond</c>, so a maximum reads as the calculation of the effect overriding it on the owning hero.
    /// </summary>
    private Placeholder? Foreign(Placeholder placeholder, string? assetName, UObject? cdo)
    {
        if (placeholder.DynamicTextAbility is not { } objectPath) return null;
        if (placeholder.DynamicTextFloatIdentifier is not { } identifier) return null;
        if (DefaultOf(objectPath) is not { } ability) return null;

        var read = new List<string>();

        if (Answer(ability, identifier, read) is not { } reading)
        {
            return Magnitudes.ByHero(placeholder, ability, identifier, cdo);
        }

        var ranks = Ranked(ability, identifier, read);

        if (reading.IsNumber)
        {
            return placeholder with
            {
                Value = reading.Coefficient,
                Ranks = ranks.Count > 1 ? ranks : null,
                Tickrate = reading.ScalesWithHaste ? true : null,
            };
        }

        if (reading.Attribute is not { } attribute) return null;

        if (placeholder.Percent is true)
        {
            var readings = Enumerable.Range(0, Math.Max(ranks.Count, 1))
                .Select(rank => Answer(ability, identifier, [], rank) ?? reading)
                .ToArray();

            return placeholder with
            {
                Text = $"{Shares(readings.Select(rank => rank.Coefficient))} of {attribute}",
                AttributeCap = Capped(attribute, readings),
            };
        }

        if (!attribute.StartsWith(ResourcePools.CeilingPrefix, StringComparison.Ordinal) ||
            !Pools.Channels.Contains(attribute[ResourcePools.CeilingPrefix.Length..]))
        {
            return placeholder with
            {
                Attribute = attribute,
                Coefficient = reading.Coefficient,
                ScalesWithExpertise = reading.ScalesWithExpertise ? true : null,
                Bracket = ToBracket(reading),
                AttributeCap = Capped(attribute, [reading]),
            };
        }

        if (reading.Terms is not null || reading.ScalesWithExpertise) return null;

        var channel = attribute[ResourcePools.CeilingPrefix.Length..];
        var ceilings = (assetName is null ? [] : Owners.HeroesOf(assetName))
            .Select(hero => Gains.CeilingReading(Heroes.Shipped(hero) ?? hero, channel))
            .ToArray();

        if (ceilings is not [{ Attribute: { } scaled } ceiling]) return null;

        var bracket = ToBracket(ceiling);

        return placeholder with
        {
            Attribute = scaled,
            Coefficient = Math.Round(reading.Coefficient * ceiling.Coefficient, 10),
            ScalesWithExpertise = ceiling.ScalesWithExpertise ? true : null,
            Bracket = bracket,
            ScalesOff = [.. new[] { scaled }.Concat(bracket?.Terms.Select(term => term.Attribute) ?? []).Distinct().Order(StringComparer.Ordinal)],
        };
    }

    private static AttributeCap? Capped(string? attribute, IEnumerable<DynamicTextReading> readings) =>
        attribute is not null &&
        readings.Select(reading => reading.Ceiling).OfType<double>().Distinct().ToArray() is { Length: > 0 } caps
            ? new AttributeCap(attribute, caps)
            : null;

    private static string Shares(IEnumerable<double> shares) =>
        string.Join(TraitDescriptions.RankSeparator, shares.Select(share => DynamicTextRows.Printed(share * 100) + "%"));

    /// <summary>
    /// The ability's <c>ResolveDynamicTextFloat</c> for one identifier. A body branching on the identifier is read
    /// along the branch the identifier takes, because <c>GA_Perk_Passive_DamageToHeal</c> assigns its return once per
    /// identifier and the last assignment is the duration, not the percentage its identifier 0 returns.
    /// </summary>
    private IReadOnlyList<double> Ranked(UObject ability, int identifier, IReadOnlyList<string> read)
    {
        var count = read.Select(row => _constants.Lookup(row).Record?.Ranks?.Length ?? 1).DefaultIfEmpty(1).Max();

        var answers = Enumerable.Range(0, count)
            .Select(rank => Answer(ability, identifier, [], rank)?.Coefficient)
            .OfType<double>()
            .ToArray();

        return answers.Length == count && answers.Distinct().Count() > 1 ? answers : [];
    }

    private DynamicTextReading? Answer(UObject ability, int identifier, ICollection<string> read, int rank = 0)
    {
        var bindings = CurveBindings.Collect(ability, _constants);

        return DynamicTextFloats.Of(ability).Read(
            identifier, Reader(bindings, read, rank), Borrowed(ability), Row);
    }

    private double? Row(string name) => _constants.Lookup(name).Record?.Value;

    private UObject? DefaultOf(string objectPath)
    {
        if (!_provider.TryLoadPackage(AbilityPresentationIndex.PackagePath(objectPath), out var package)) return null;

        return package.GetExports().FirstOrDefault(e => e.Name.StartsWith(DefaultPrefix, StringComparison.Ordinal));
    }

    public int NamedByToken { get; private set; }

    public int StatedByNativeLink { get; private set; }

    public int StatedAtEveryRank { get; private set; }

    public int StatedByToken { get; private set; }

    public int PrintedAsReduction { get; private set; }

    public int SynthesizedFromModifier { get; private set; }

    public int ModifiersRead { get; private set; }

    public int DurationsFromSetByCaller { get; private set; }

    private static double? SingleMagnitude(IReadOnlyList<EffectModifier> modifiers) =>
        modifiers.Count == 1 ? modifiers[0].Value : null;

    private Placeholder? Declared(
        Placeholder placeholder,
        UObject? cdo,
        DynamicTextFloatBody declared,
        IReadOnlyList<CurveBinding> bindings,
        ICollection<string> spent)
    {
        if (placeholder.FromOwnConstants is not true) return null;
        if (placeholder.DynamicTextFloatIdentifier is not { } identifier) return null;

        var read = new List<string>();
        var borrowed = Borrowed(cdo);

        if (declared.Read(identifier, Reader(bindings, read), borrowed, Row) is { } reading)
        {
            foreach (var row in read) spent.Add(row);

            return reading.IsNumber
                ? placeholder with
                {
                    Value = reading.Coefficient,
                    Tickrate = reading.ScalesWithHaste ? true : null,
                }
                : placeholder with
                {
                    Coefficient = reading.Coefficient,
                    Attribute = reading.Attribute ?? placeholder.Attribute,
                    ScalesWithExpertise = reading.ScalesWithExpertise ? true : null,
                    Bracket = ToBracket(reading),
                    AttributeCap = Capped(reading.Attribute, [reading]),
                    Tickrate = reading.ScalesWithHaste ? true : null,
                };
        }

        if (cdo is null) return null;

        read.Clear();

        if (DynamicTextRanges.For(cdo, identifier, Reader(bindings, read), borrowed) is not { } range) return null;

        foreach (var row in read) spent.Add(row);

        return placeholder with
        {
            Coefficient = range.Coefficient,
            Attribute = range.Attribute ?? placeholder.Attribute,
            Spread = range.Spread,
            ScalesWithExpertise = range.ScalesWithExpertise ? true : null,
            Bracket = ToBracket(range),
            AttributeCap = Capped(range.Attribute, [range]),
        };
    }

    private const string DefaultPrefix = "Default__";

    private Func<string, string, double?>? Borrowed(UObject? cdo) =>
        cdo is null
            ? null
            : (holder, property) =>
            {
                if (PropertyWalk.GetString(cdo, holder) is not { } classPath) return null;
                if (!_provider.TryLoadPackage(AbilityPresentationIndex.PackagePath(classPath), out var package))
                {
                    return null;
                }

                var referenced = package.GetExports()
                    .FirstOrDefault(e => e.Name.StartsWith(DefaultPrefix, StringComparison.Ordinal));

                return referenced is null
                    ? null
                    : Scalable(CurveBindings.Collect(referenced, _constants), property)?.Value;
            };

    private static PlaceholderBracket? ToBracket(DynamicTextReading reading) =>
        reading.Terms is not { Count: > 0 } terms
            ? null
            : new PlaceholderBracket(
                [.. terms.Select(term => new PlaceholderTerm(term.Attribute, term.Coefficient))],
                reading.Addend ?? 0);

    private static Func<string, double?> Reader(
        IReadOnlyList<CurveBinding> bindings, ICollection<string> read, int? rank = null) =>
        property =>
        {
            if ((Scalable(bindings, property) ?? (rank is null ? null : Scalable(bindings, property, ranked: true))) is not { } binding)
            {
                return null;
            }

            read.Add(binding.RowName);
            return (rank is { } at && binding.Values is { } values && at < values.Length ? values[at] : binding.Value) * binding.Multiplier;
        };

    private static CurveBinding? Scalable(IReadOnlyList<CurveBinding> bindings, string property, bool ranked = false)
    {
        var wanted = Numbers.Normalize(property);

        var matched = bindings
            .Where(b => b.Value is not null && (ranked || b.Values is null))
            .Where(b => Numbers.Normalize(Leaf(b.Property)) == wanted)
            .ToArray();

        return matched.Select(b => b.Value!.Value).Distinct().Count() == 1 ? matched[0] : null;
    }

    private static string Leaf(string property) => property[(property.LastIndexOf('.') + 1)..];

    private IReadOnlyList<AbilityCoefficient>? Stated(
        IReadOnlyDictionary<string, object?> reachable,
        IReadOnlySet<string> own,
        IReadOnlySet<string> taken,
        string? tuning,
        EffectSpreads bands,
        EffectBand? ownBand,
        IReadOnlyList<string> capturedAttributes)
    {
        var stated = Coefficients.All(reachable, own, taken);

        if (stated.Count == 0) return null;

        StatedCoefficients += stated.Count;

        return
        [
            .. stated.Select(coefficient => new AbilityCoefficient(
                Coefficients.Captured(coefficient.Attribute, capturedAttributes), coefficient.Value)
            {
                Part = coefficient.Part,
                Spread = Band(coefficient.Key, tuning, bands, ownBand, null),
            }),
        ];
    }

    public int StatedCoefficients { get; private set; }

    public int NamespaceFromBindings { get; private set; }

    private double? Band(
        string coefficientKey,
        string? tuning,
        EffectSpreads bands,
        EffectBand? ownBand,
        EffectBand? tokenBand)
    {
        var reading = Spread.For(coefficientKey, tuning, _constants, bands, ownBand, tokenBand);

        if (reading.Band is not null) _spreadSources.TryAdd(coefficientKey, reading.Overridden);
        return reading.Band;
    }

    private const double SingleCast = 1;

    private ChargeCounts Charged(UObject? cdo)
    {
        if (cdo is null) return ChargeCounts.None;

        var counts = MaximumCharges.Of(cdo, _constants, _mappings);

        return counts.Charges == SingleCast ? counts with { Charges = null } : counts;
    }

    private bool CastTimeScalesWithHaste(UObject? cdo) =>
        cdo is not null && ClassDefaults.Inherited(cdo, HasteScalingField, _provider)?.GenericValue is true;

    private const string HasteScalingField = "ScaleTimeWithHaste";

    private IReadOnlyList<int> HasteGrantedBy(UObject cdo, double? charges)
    {
        if (charges > 1) return [];
        if (_cooldowns.Charged(cdo)?.TimeRateScalesOff?.Contains(CooldownScaling.HasteAttribute) is not true) return [];

        return
        [
            .. MaximumCharges.Raising(cdo, _constants, _mappings)
                .SelectMany(tag => AugmentationsGranting().GetValueOrDefault(tag) ?? [])
                .Distinct()
                .Order(),
        ];
    }

    private IReadOnlyList<int> AccelerationGrantedBy(string? category) =>
        category is null ? [] : AugmentationsAccelerating().GetValueOrDefault(category) ?? [];

    private Dictionary<string, List<int>> AugmentationsGranting() => IndexAugmentations().ByGrantedTag;

    private Dictionary<string, List<int>> AugmentationsAccelerating() => IndexAugmentations().ByAcceleratedCategory;

    private AugmentationIndex IndexAugmentations()
    {
        if (_augmentations is { } built) return built;

        var granting = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var accelerating = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        foreach (var tag in _tags)
        {
            if (!tag.Table.Equals(TalentTrees.AugmentationTable, StringComparison.OrdinalIgnoreCase)) continue;
            if (LoadDefaultObject(FindAsset(tag.Name)) is not { } augmentation) continue;

            foreach (var granted in PropertyWalk.GetTags(augmentation, GrantedTagsField) ?? [])
            {
                Index(granting, granted, tag.NetId);
            }

            foreach (var effect in ClassPaths(augmentation, GrantedEffectsField))
            {
                foreach (var cooldownType in _cooldowns.CooldownTypesAccelerated(effect))
                {
                    if (Categories.NamedBy(cooldownType) is { } category) Index(accelerating, category, tag.NetId);
                }
            }
        }

        return _augmentations = new AugmentationIndex(granting, accelerating);
    }

    private static void Index(Dictionary<string, List<int>> index, string key, int netId)
    {
        if (!index.TryGetValue(key, out var ids)) index[key] = ids = [];
        if (!ids.Contains(netId)) ids.Add(netId);
    }

    private static IEnumerable<string> ClassPaths(IPropertyHolder holder, string field)
    {
        if (PropertyWalk.Get(holder, field)?.GenericValue is not UScriptArray listed) yield break;

        foreach (var entry in listed.Properties)
        {
            if (PropertyWalk.AsString(entry?.GenericValue) is { } path && path.Contains('/')) yield return path;
        }
    }

    private sealed record AugmentationIndex(
        Dictionary<string, List<int>> ByGrantedTag, Dictionary<string, List<int>> ByAcceleratedCategory);

    private static Dictionary<string, string> TalentGates(UObject cdo, IEnumerable<string> groups)
    {
        var gates = new Dictionary<string, string>(StringComparer.Ordinal);
        var wanted = new HashSet<string>(groups, StringComparer.OrdinalIgnoreCase);

        foreach (var property in PropertyWalk.Walk(cdo))
        {
            if (!property.Name.EndsWith(TagSuffix, StringComparison.Ordinal)) continue;
            if (PropertyWalk.AsString(property.Value) is not { } tag) continue;
            if (!tag.StartsWith(TalentTagPrefix, StringComparison.Ordinal)) continue;

            var talent = HeroNames.LastSegment(tag);
            if (wanted.Contains(talent)) gates.TryAdd(talent, tag);
        }

        return gates;
    }

    private static IReadOnlyDictionary<string, string>? Empty(Dictionary<string, string> map) =>
        map.Count == 0 ? null : map;

    private readonly SortedSet<string> _talentTagsByName = new(StringComparer.Ordinal);

    /// <summary>Granted talent tags whose namespace is the talent name below a path other than the tag's.</summary>
    public IReadOnlyCollection<string> TalentTagsByName => _talentTagsByName;

    private void SupplementTalent(SplitNumbers split, string tag)
    {
        if (TuningNamespace.ForTalentTag(tag, _constants) is not { } scope) return;

        if (TuningNamespace.ByTalentName(tag, _constants)) _talentTagsByName.Add(tag);

        foreach (var record in _constants.AllUnder(scope))
        {
            if (!split.Rows.Add(record.Key)) continue;

            split.Rest[record.Key] = record.Values is { Length: > 1 } ranks ? ranks : (object?)record.Value;
            NamespaceSupplied++;
        }
    }

    public int NamespaceCorroborated { get; private set; }

    private static bool Corroborates(
        IReadOnlyDictionary<string, double> bound, ConstantRecord record, string leaf) =>
        Numbers.Field(leaf) is not null &&
        record.Value is { } declared &&
        bound.TryGetValue(record.Key, out var applied) &&
        applied == declared;

    /// <summary>
    /// Rows directly under a namespace other than the entity's own that a row it binds sits in, such as the spawned
    /// turret's <c>Mosse.ProjectileTurret.Duration</c> beside the bound <c>Mosse.ProjectileTurret.FiringPeriod</c>. A
    /// namespace with a talent segment is the talent's, so its rows are left to the talent.
    /// </summary>
    private Dictionary<string, object?> Beside(
        IReadOnlySet<string> bound,
        string? tuning,
        IReadOnlyDictionary<string, object?> baseline)
    {
        var beside = new Dictionary<string, object?>(StringComparer.Ordinal);

        var scopes = bound
            .Where(row => row.LastIndexOf('.') > 0)
            .Select(row => row[..row.LastIndexOf('.')])
            .Where(scope => !scope.Equals(tuning, StringComparison.OrdinalIgnoreCase) && _constants.IsNamespace(scope) &&
                            !scope.Split('.').Any(part => part is "Talent" or "Talents"))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var scope in scopes)
        {
            foreach (var record in _constants.DirectlyUnder(scope))
            {
                if (bound.Contains(record.Key) || record.Value is not { } value) continue;

                var key = TuningNamespace.Relative(record.Key, tuning);
                if (baseline.ContainsKey(key)) continue;

                beside.TryAdd(key, record.Values is { Length: > 1 } ranks ? ranks : value);
            }
        }

        return beside;
    }

    /// <summary>
    /// Rows directly under the entity's namespace that it does not bind. An ability with none of its own name
    /// has the namespace of a row it binds. It takes no row <paramref name="others"/> has: where another ability is
    /// named for the namespace, the rows another ability or effect binds, and otherwise, unless its last
    /// segment is the ability's, the <c>Duration</c> and <c>Period</c> rows an effect binds as its own. A row of its Blueprint parent or of an actor it spawns is its own.
    /// </summary>
    private void Supplement(SplitNumbers split, string? tuning, IReadOnlyDictionary<string, double> bound, IReadOnlySet<string> others)
    {
        if (tuning is null) return;

        foreach (var record in _constants.DirectlyUnder(tuning))
        {
            var leaf = record.Key[(tuning.Length + 1)..];

            var claimed = split.Rows.Contains(record.Key);
            if (claimed ? !Corroborates(bound, record, leaf) : others.Contains(record.Key)) continue;
            var binding = new CurveBinding(leaf, record.Key)
            {
                Value = record.Value,
                Values = record.Values is { Length: > 1 } ranks ? ranks : null,
                ConstantsTable = record.Table,
                NamespaceOnly = !claimed,
            };

            var one = Numbers.Split([binding], tuning);
            split.Rows.Add(record.Key);

            foreach (var (field, value) in one.ByName)
            {
                if (!split.ByName.TryAdd(field, value)) continue;

                split.Won[field] = binding;

                if (claimed) NamespaceCorroborated++; else NamespaceSupplied++;

                foreach (var (key, row) in one.Promoted)
                {
                    split.Promoted[key] = row;
                    split.Own.Add(key);
                }
            }

            foreach (var (key, value) in one.Rest)
            {
                if (!split.Rest.TryAdd(key, value)) continue;

                split.Own.Add(key);
                NamespaceSupplied++;
            }
        }
    }

    private HashSet<string> ReachedRows(UObject ability)
    {
        var parents = ClassDefaults.Chain(ability, _provider).Skip(1).ToArray();

        return RowSinks.SpawnedPaths(ability)
            .Select(LoadClassDefault)
            .OfType<UObject>()
            .Concat(parents)
            .SelectMany(holder => CurveBindings.Collect(holder, _constants))
            .Concat(parents.SelectMany(parent => Effects(parent, null)).SelectMany(effect => effect.Constants ?? []))
            .Select(binding => binding.RowName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static double? Shown(double? cooldown, GlobalCooldown? globalCooldown) =>
        cooldown is not { } seconds || seconds <= 0 || seconds < globalCooldown?.Duration ? null : cooldown;

    private (double? Seconds, FieldSource? Source) Cooldown(UObject? cdo, ChargeCounts charges, SplitNumbers split)
    {
        if (cdo is not null && _abilityCooldowns.Declares(cdo)) return _abilityCooldowns.Read(cdo, charges);
        var won = split.Won.GetValueOrDefault(Numbers.Cooldown);
        if (cdo is not null && won is { NamespaceOnly: true } && _abilityCooldowns.HasDurationField(cdo)) return (null, null);

        return (Number(split, Numbers.Cooldown), won is null ? null : FieldSources.Of(won));
    }

    private static double? Number(SplitNumbers split, string field) =>
        split.ByName.TryGetValue(field, out var value) ? value : null;

    private static IReadOnlyDictionary<string, object?> Rejoined(
        Dictionary<string, object?> baseline,
        Dictionary<string, object?> claimed,
        IReadOnlyDictionary<string, double> promoted)
    {
        if (claimed.Count == 0 && promoted.Count == 0) return baseline;

        var all = new Dictionary<string, object?>(baseline, StringComparer.Ordinal);
        foreach (var (key, value) in claimed) all[key] = value;
        foreach (var (key, value) in promoted) all.TryAdd(key, value);

        return Numbers.SplitTalents(all).Baseline;
    }

    private static double? Single(IReadOnlyDictionary<string, object?> constants)
    {
        double? only = null;

        foreach (var value in constants.Values)
        {
            if (Flat(value) is not { } number) continue;
            if (only is not null) return null;
            only = number;
        }

        return only;
    }

    private static double[]? EveryRank(IReadOnlyDictionary<string, object?> constants) =>
        constants.Values.ToArray() is [double?[] { Length: > 1 } ranks] && Array.TrueForAll(ranks, step => step is not null)
            ? [.. ranks.Select(step => step!.Value)]
            : null;

    private static double? Flat(object? value) => value switch
    {
        double number => number,
        double?[] { Length: > 0 } ranks when ranks[0] is { } first && Array.TrueForAll(ranks, step => step == first) =>
            first,
        _ => null,
    };

    internal static Entity FillFrom(Entity outer, IReadOnlyList<Entity> inner)
    {
        var filled = outer;
        foreach (var ability in inner) filled = Fill(filled, ability);

        var cooldown = Agreed(outer.Cooldown, inner, ability => ability.Cooldown);

        return filled with
        {
            CastTime = Agreed(outer.CastTime, inner, ability => ability.CastTime),
            ChannelTime = Agreed(outer.ChannelTime, inner, ability => ability.ChannelTime),
            ChannelTick = Agreed(outer.ChannelTick, inner, ability => ability.ChannelTick),
            Cooldown = cooldown,
            CooldownDurationScalesOff = cooldown is null ? null : filled.CooldownDurationScalesOff,
            CooldownTimeRateScalesOff = cooldown is null ? null : filled.CooldownTimeRateScalesOff,
            CooldownHasteGrantedBy = cooldown is null ? null : filled.CooldownHasteGrantedBy,
            CooldownAccelerationGrantedBy = cooldown is null ? null : filled.CooldownAccelerationGrantedBy,
            Charges = Agreed(outer.Charges, inner, ability => ability.Charges),
            Cost = Agreed(outer.Cost, inner, ability => ability.Cost),
            Range = Agreed(outer.Range, inner, ability => ability.Range),
            MinRange = Agreed(outer.MinRange, inner, ability => ability.MinRange),
            Radius = Agreed(outer.Radius, inner, ability => ability.Radius),
            Duration = Agreed(outer.Duration, inner, ability => ability.Duration),
            Period = Agreed(outer.Period, inner, ability => ability.Period),
            FieldSources = FilledSources(outer, inner),
        };
    }

    private static readonly (string Member, Func<Entity, object?> Read)[] FilledFields =
    [
        (nameof(Entity.MaxTargets), ability => ability.MaxTargets),
        (nameof(Entity.GlobalCooldown), ability => ability.GlobalCooldown),
        (nameof(Entity.CastTime), ability => ability.CastTime),
        (nameof(Entity.ChannelTime), ability => ability.ChannelTime),
        (nameof(Entity.ChannelTick), ability => ability.ChannelTick),
        (nameof(Entity.Cooldown), ability => ability.Cooldown),
        (nameof(Entity.Charges), ability => ability.Charges),
        (nameof(Entity.Cost), ability => ability.Cost),
        (nameof(Entity.Range), ability => ability.Range),
        (nameof(Entity.MinRange), ability => ability.MinRange),
        (nameof(Entity.Radius), ability => ability.Radius),
        (nameof(Entity.Duration), ability => ability.Duration),
        (nameof(Entity.Period), ability => ability.Period),
    ];

    /// <summary>
    /// The outer ability's sources, and for a field the outer ability has no value for, the source of the first granted
    /// ability with a value. <see cref="Fill"/> and <see cref="Agreed"/> take that ability's value.
    /// </summary>
    private static IReadOnlyDictionary<string, FieldSource>? FilledSources(Entity outer, IReadOnlyList<Entity> inner)
    {
        var sources = outer.FieldSources;

        foreach (var (member, read) in FilledFields)
        {
            if (read(outer) is not null) continue;
            if (inner.FirstOrDefault(ability => read(ability) is not null) is not { } granted) continue;

            sources = FieldSources.Set(sources, member, FieldSources.Get(granted.FieldSources, member));
        }

        return sources;
    }

    private static double? Agreed(double? own, IReadOnlyList<Entity> granted, Func<Entity, double?> read)
    {
        if (own is not null) return own;

        double? agreed = null;

        foreach (var ability in granted)
        {
            if (read(ability) is not { } value) continue;
            if (agreed is { } first && first != value) return null;

            agreed = value;
        }

        return agreed;
    }

    private static Entity Fill(Entity outer, Entity inner) => outer with
    {
        DisplayName = outer.DisplayName ?? inner.DisplayName,
        Description = outer.Description ?? inner.Description,
        Detail = outer.Detail ?? inner.Detail,
        Icon = outer.Icon ?? inner.Icon,
        Tags = outer.Tags ?? inner.Tags,
        Category = outer.Category ?? inner.Category,
        ChargesByLevelType = outer.ChargesByLevelType ?? inner.ChargesByLevelType,
        TargetCountFalloff = Union(outer.TargetCountFalloff, inner.TargetCountFalloff),
        StaggerDeltas = Union(outer.StaggerDeltas, inner.StaggerDeltas),
        ExpertiseScaling = outer.ExpertiseScaling ?? inner.ExpertiseScaling,
        MaxTargets = outer.MaxTargets ?? inner.MaxTargets,
        Resource = outer.Resource ?? inner.Resource,
        CastTimeScalesWithHaste = outer.CastTimeScalesWithHaste ?? inner.CastTimeScalesWithHaste,
        GlobalCooldown = outer.GlobalCooldown ?? inner.GlobalCooldown,
        GlobalCooldownScalesWithHaste = outer.GlobalCooldownScalesWithHaste ?? inner.GlobalCooldownScalesWithHaste,
        CooldownDurationScalesOff = outer.CooldownDurationScalesOff ?? inner.CooldownDurationScalesOff,
        CooldownTimeRateScalesOff = outer.CooldownTimeRateScalesOff ?? inner.CooldownTimeRateScalesOff,
        CooldownHasteGrantedBy = outer.CooldownHasteGrantedBy ?? inner.CooldownHasteGrantedBy,
        CooldownAccelerationGrantedBy = outer.CooldownAccelerationGrantedBy ?? inner.CooldownAccelerationGrantedBy,
        ScalesOff = Union(outer.ScalesOff, inner.ScalesOff),
        Coefficients = Union(outer.Coefficients, inner.Coefficients),
        Generates = Union(outer.Generates, inner.Generates),
        Thresholds = Union(outer.Thresholds, inner.Thresholds),
        SetByCallerScaling = outer.SetByCallerScaling ?? inner.SetByCallerScaling,
        ProcRolls = Union(outer.ProcRolls, inner.ProcRolls),
        Tuning = outer.Tuning ?? inner.Tuning,
        Declares = Union(outer.Declares, inner.Declares),
        Placeholders = Union(outer.Placeholders, inner.Placeholders),
        Constants = Union(outer.Constants, inner.Constants),
        ConstantsByRank = Union(outer.ConstantsByRank, inner.ConstantsByRank),
        Talents = UnionTalents(outer.Talents, inner.Talents),
        TalentGates = Union(outer.TalentGates, inner.TalentGates),
        GrantedTags = Union(outer.GrantedTags, inner.GrantedTags),
        DurationGates = Union(outer.DurationGates, inner.DurationGates),
        DurationsByTag = outer.DurationsByTag ?? inner.DurationsByTag,
        Rows = Union(outer.Rows, inner.Rows),
        TagRows = Union(outer.TagRows, inner.TagRows),
        NamespaceRows = Union(outer.NamespaceRows, inner.NamespaceRows),
        GatedAdds = Union(outer.GatedAdds, inner.GatedAdds),
        GatedEffects = Union(outer.GatedEffects, inner.GatedEffects),
        ReachedEffects = Union(outer.ReachedEffects, inner.ReachedEffects),
        TestedTags = Union(outer.TestedTags, inner.TestedTags),
        AddedTags = Union(outer.AddedTags, inner.AddedTags),
        GatedConstants = Union(outer.GatedConstants, inner.GatedConstants),
        GatedModifiers = Union(outer.GatedModifiers, inner.GatedModifiers),
        RowUses = UnionUses(outer.RowUses, inner.RowUses),
        OwnRows = Union(outer.OwnRows, inner.OwnRows),
        Replacements = Union(outer.Replacements, inner.Replacements),
        CooldownTerms = outer.CooldownTerms ?? inner.CooldownTerms,
        TimeRates = outer.TimeRates ?? inner.TimeRates,
        ForeignReads = outer.ForeignReads is null || inner.ForeignReads is null
            ? outer.ForeignReads ?? inner.ForeignReads
            : [.. outer.ForeignReads.Concat(inner.ForeignReads).Distinct()],
    };

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>>? UnionTalents(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>>? first,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>>? second)
    {
        if (first is null || second is null) return first ?? second;

        var merged = new Dictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.Ordinal);
        foreach (var source in new[] { first, second })
        {
            foreach (var (talent, fields) in source)
            {
                if (merged.TryGetValue(talent, out var existing))
                {
                    merged[talent] = Union(existing, fields)!;
                    continue;
                }
                merged[talent] = fields;
            }
        }

        return merged;
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>>? UnionUses(
        IReadOnlyDictionary<string, IReadOnlyList<string>>? first,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? second)
    {
        if (first is null || second is null) return first ?? second;

        var merged = new Dictionary<string, IReadOnlyList<string>>(first, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in second)
        {
            merged[key] = merged.TryGetValue(key, out var held) ? Union(held, value)! : value;
        }

        return merged;
    }

    private static IReadOnlyList<string>? Union(IReadOnlyList<string>? first, IReadOnlyList<string>? second)
    {
        if (first is null || second is null) return first ?? second;
        return [.. first.Concat(second).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    private static IReadOnlyList<AbilityCoefficient>? Union(
        IReadOnlyList<AbilityCoefficient>? first, IReadOnlyList<AbilityCoefficient>? second)
    {
        if (first is null || second is null) return first ?? second;
        return [.. first.Concat(second).Distinct()];
    }

    private static IReadOnlyList<TargetCountFalloffSource>? Union(
        IReadOnlyList<TargetCountFalloffSource>? first, IReadOnlyList<TargetCountFalloffSource>? second)
    {
        if (first is null || second is null) return first ?? second;
        return [.. first.Concat(second).Distinct()];
    }

    private static IReadOnlyList<StaggerDeltaSource>? Union(
        IReadOnlyList<StaggerDeltaSource>? first, IReadOnlyList<StaggerDeltaSource>? second)
    {
        if (first is null || second is null) return first ?? second;

        return [.. first.Concat(second.Where(delta =>
            !first.Any(held => held.Effect == delta.Effect && held.Formula == delta.Formula)))];
    }

    private static IReadOnlyList<ProcRoll>? Union(IReadOnlyList<ProcRoll>? first, IReadOnlyList<ProcRoll>? second)
    {
        if (first is null || second is null) return first ?? second;

        var merged = new List<ProcRoll>(first);
        foreach (var roll in second)
        {
            if (!merged.Any(held => ProcRolls.Same(held, roll))) merged.Add(roll);
        }

        return merged;
    }

    private static IReadOnlyList<Threshold>? Union(IReadOnlyList<Threshold>? first, IReadOnlyList<Threshold>? second)
    {
        if (first is null || second is null) return first ?? second;
        return [.. first.Concat(second).Distinct()];
    }

    private static IReadOnlyList<ResourceGain>? Union(
        IReadOnlyList<ResourceGain>? first, IReadOnlyList<ResourceGain>? second)
    {
        if (first is null || second is null) return first ?? second;
        return ResourceGains.Ordered(ResourceGains.Collapsed(first.Concat(second).Distinct()));
    }

    private static IReadOnlyDictionary<string, T>? Union<T>(
        IReadOnlyDictionary<string, T>? first, IReadOnlyDictionary<string, T>? second)
    {
        if (first is null || second is null) return first ?? second;

        var merged = new Dictionary<string, T>(first, StringComparer.Ordinal);
        foreach (var (key, value) in second) merged.TryAdd(key, value);
        return merged;
    }

    private (Entity? Entity, string? Path) ResolveGranted(
        UObject? cdo, List<Variant> variants, bool restricted, IconWriter? icons)
    {
        if (cdo is null) return (null, null);
        if (PropertyWalk.GetString(cdo, MappingKeyField) is not { } key) return (null, null);

        var matches = Mappings.FindAll(key);
        if (matches.Count == 0) return (null, null);

        var distinct = matches.Select(m => m.Asset).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (distinct.Length == 1) return (LoadAugmentation(distinct[0], icons), distinct[0]);

        foreach (var (hero, assetPath) in matches)
        {
            var variant = variants.FirstOrDefault(v => v.Hero.Equals(hero, StringComparison.OrdinalIgnoreCase));
            if (variant is null)
            {
                if (restricted) continue;
                variant = new Variant(hero) { HeroName = Heroes.Shipped(hero) };
                variants.Add(variant);
            }

            variant.Grants = LoadAugmentation(assetPath, icons);
            variant.GrantsId = _augmentationIds.For(assetPath);
        }

        variants.Sort((a, b) => string.Compare(a.HeroName ?? a.Hero, b.HeroName ?? b.Hero, StringComparison.OrdinalIgnoreCase));
        return (null, null);
    }

    private List<EffectRef> Effects(UObject asset, IReadOnlySet<string>? shown) =>
        [.. GameplayEffects.Reached(asset, _effectNames, shown)
            .Select(reference => GameplayEffects.Resolve(
                _provider, _constants, _presets, Locate(reference.Name, reference.Path), _unbindableSpreadRows))];

    private string Locate(string effectName, string path) =>
        path.Contains('/') ? path : FindAsset(effectName)?.ObjectPath ?? path;

    private static readonly string[] EffectTagFamilies = ["EffectType.", "EffectLogic.", "EffectVisualization."];

    private List<string> EffectTags(UObject cdo) =>
        [.. EffectAssetTags.Of(cdo, _provider)
            .Where(tag => EffectTagFamilies.Any(family => tag.StartsWith(family, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)];

    private static List<string> AbilityTypes(UObject cdo) =>
        [.. (PropertyWalk.GetTags(cdo, "AbilityTags") ?? [])
            .Where(t => t.StartsWith(AbilityTypePrefix, StringComparison.Ordinal))
            .Select(t => t[AbilityTypePrefix.Length..])
            .Order(StringComparer.Ordinal)];

    private List<Entity> GrantedAbilities(UObject asset, IconWriter? icons) =>
        [.. PropertyWalk.Walk(asset)
            .Where(p => p.Path.StartsWith("GrantedAbilities[", StringComparison.Ordinal))
            .Select(p => PropertyWalk.AsString(p.Value))
            .OfType<string>()
            .Select(path => ResolveAbility(path, icons))];

    private static IEnumerable<string> LegendaryStatPaths(UObject cdo) =>
        PropertyWalk.Walk(cdo)
            .Where(p => p.Path.StartsWith("LegendaryStats[", StringComparison.Ordinal))
            .Select(p => PropertyWalk.AsString(p.Value))
            .OfType<string>();

    private List<Entity> LegendaryStats(UObject cdo, IconWriter? icons) =>
        [.. LegendaryStatPaths(cdo).Select(path => LoadAugmentation(path, icons))];

    private List<int> LegendaryStatIds(UObject cdo) =>
        [.. LegendaryStatPaths(cdo).Select(_augmentationIds.For).OfType<int>()];

    private List<LegendaryStatText> UntaggedLegendaryStats(UObject cdo, IconWriter? icons) =>
        [.. LegendaryStatPaths(cdo)
            .Select((path, position) => (Path: path, Position: position))
            .Where(stat => _augmentationIds.For(stat.Path) is null)
            .Select(stat => (stat.Position, Loaded: LoadAugmentation(stat.Path, icons)))
            .Where(stat => stat.Loaded.DisplayName is not null)
            .Select(stat => new LegendaryStatText(stat.Position, stat.Loaded.DisplayName!)
            {
                Description = stat.Loaded.Description,
            })];

    public Entity LoadAugmentation(string assetPath, IconWriter? icons)
    {
        if (Load(assetPath) is not { } export) return new Entity();

        var own = Body(
            export,
            AbilityPresentationIndex.AssetName(assetPath),
            Display.From(null, export),
            null,
            icons);

        return FillFrom(own, GrantedAbilities(export, icons));
    }

    public Entity ResolveAbility(string assetPath, IconWriter? icons)
    {
        if (Load(assetPath) is not { } cdo) return new Entity();

        var name = AbilityPresentationIndex.AssetName(assetPath);
        var presentation = Presentation.Find(name);

        return Body(cdo, name, Display.From(presentation?.Row, cdo), presentation?.Row, icons);
    }

    private UObject? Load(string assetPath)
    {
        var package = AbilityPresentationIndex.PackagePath(assetPath);
        if (!_provider.TryLoadPackage(package, out var loaded)) return null;

        var exports = loaded.GetExports().ToArray();
        return exports.FirstOrDefault(e => e.Name.StartsWith("Default__", StringComparison.Ordinal))
            ?? exports.FirstOrDefault();
    }

    private static IEnumerable<string> Spellings(string name) =>
        new[] { name, name + "_C", name.EndsWith("_C", StringComparison.Ordinal) ? name[..^2] : name }
            .Distinct(StringComparer.OrdinalIgnoreCase);

    private FAssetData? FindAsset(string name)
    {
        if (_byPrimaryAssetName.TryGetValue(name, out var primary)) return primary;
        if (_byAssetName.TryGetValue(name, out var byName)) return byName;
        return _petsByTag.GetValueOrDefault(name) ?? _mountsByTag.GetValueOrDefault(name);
    }

    private void IndexMounts()
    {
        foreach (var asset in _assets)
        {
            if (!asset.AssetClass.Text.Equals(MountClass, StringComparison.Ordinal)) continue;
            if (LoadDefaultObject(asset) is not { } mount) continue;
            if (PropertyWalk.GetString(mount, MountIdField) is not { } tag) continue;

            if (!_mountsByTag.TryAdd(tag, asset))
            {
                throw new InvalidOperationException(
                    $"Two {MountClass} assets declare {tag} as their {MountIdField}, so the mount it names has " +
                    "two definitions.");
            }
        }
    }

    private void IndexPets()
    {
        foreach (var asset in _assets)
        {
            if (!asset.AssetClass.Text.Equals("CRCompanionPetAsset", StringComparison.Ordinal)) continue;
            if (LoadDefaultObject(asset) is not { } pet) continue;
            if (PropertyWalk.GetString(pet, "PetID") is not { } tag) continue;
            if (tag.EndsWith(".None", StringComparison.OrdinalIgnoreCase)) continue;

            _petsByTag.TryAdd(tag, asset);
        }
    }

    private void IndexAssets()
    {
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var asset in _assets)
        {
            if (AssetRegistry.TagValue(asset, "PrimaryAssetName") is { } primary)
            {
                _byPrimaryAssetName.TryAdd(primary, asset);
            }

            if (asset.AssetClass.Text.Equals(TextureClass, StringComparison.Ordinal)) continue;

            var name = asset.AssetName.Text;
            if (ambiguous.Contains(name)) continue;
            if (_byAssetName.TryAdd(name, asset)) continue;

            _byAssetName.Remove(name);
            ambiguous.Add(name);
        }

        IndexGrantedClasses(ambiguous);
    }

    /// <summary>
    /// Gives a name several assets share to the class a live talent grants. Two classes are named
    /// <c>GE_Warmaster_Talent_IncreasedBlockChance</c>: Guarded Veteran grants one, and a retired talent alone grants
    /// the other.
    /// </summary>
    private void IndexGrantedClasses(IReadOnlySet<string> ambiguous)
    {
        var granted = TalentTrees.LiveAugmentations(_provider, _assets, _tags)
            .Select(path => _provider.TryLoadPackage(AbilityPresentationIndex.PackagePath(path), out var package) ? package : null)
            .SelectMany(package => package?.GetExports() ?? [])
            .SelectMany(augmentation => ClassPaths(augmentation, GrantedEffectsField))
            .Where(path => ambiguous.Contains(ClassName(path)))
            .Select(AbilityPresentationIndex.PackagePath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var shared in _assets
            .Where(asset => granted.Contains(asset.PackageName.Text))
            .GroupBy(asset => asset.AssetName.Text, StringComparer.OrdinalIgnoreCase)
            .Where(shared => ambiguous.Contains(shared.Key)))
        {
            if (shared.ToArray() is [var only]) _byAssetName[shared.Key] = only;
        }
    }

    private UObject? LoadClassDefault(string classPath)
    {
        if (!_provider.TryLoadPackage(AbilityPresentationIndex.PackagePath(classPath), out var package)) return null;

        return package.GetExports().FirstOrDefault(e => e.Name.StartsWith("Default__", StringComparison.Ordinal));
    }

    /// <summary>
    /// Each asset's default object, loaded once. The constructor's name, icon, gain and falloff
    /// readers and <see cref="Resolve"/> each ask for the same effect and ability defaults.
    /// </summary>
    /// <summary>
    /// Rows unread Blueprint variables alone bind. A row a property or another variable binds is read, and so is a row
    /// any other Blueprint or table names.
    /// </summary>
    private IReadOnlyCollection<string> UnreadRows()
    {
        var unread = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in _abilityNames.Concat(_effectNames))
        {
            if (FindAsset(name) is not { } asset || LoadDefaultObject(asset) is not { } cdo) continue;

            foreach (var binding in CurveBindings.Collect(cdo, _constants))
            {
                if (!UnreadVariables.Holds(cdo, RowSinks.Head(binding.Property)))
                {
                    _boundRows.Add(binding.RowName);
                    if (binding.Property is PeriodField or DurationRowField && _effectNames.Contains(name)) _timingRows.Add(binding.RowName);
                    continue;
                }

                if (!unread.TryGetValue(binding.RowName, out var packages)) unread[binding.RowName] = packages = new(StringComparer.OrdinalIgnoreCase);
                packages.Add(asset.PackageName.Text);
            }
        }

        foreach (var row in _boundRows) unread.Remove(row);

        var named = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        var talented = _constants.Keys
            .Where(row => row.Contains(".Talent.", StringComparison.OrdinalIgnoreCase) ||
                          row.Contains(".Talents.", StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var namers = new ConcurrentDictionary<string, ConcurrentDictionary<string, byte>>(StringComparer.OrdinalIgnoreCase);

        var naming = _assets
            .Where(asset => NamingClasses.Any(kind => asset.AssetClass.Text.Contains(kind, StringComparison.Ordinal)))
            .Select(asset => asset.PackageName.Text)
            .Distinct(StringComparer.OrdinalIgnoreCase);

        Parallel.ForEach(naming, path =>
        {
            if (!_provider.TryLoadPackage(path, out var package)) return;

            foreach (var entry in package.NameMap)
            {
                if (entry.Name is not { } name) continue;
                if (unread.TryGetValue(name, out var binding) && !binding.Contains(path)) named.TryAdd(name, 0);

                if (talented.Contains(name))
                {
                    namers.GetOrAdd(name, _ => new(StringComparer.OrdinalIgnoreCase)).TryAdd(path, 0);
                }
            }
        });

        foreach (var (row, packages) in namers)
        {
            _rowNamers[row] = packages.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        return [.. unread.Keys.Where(row => !named.ContainsKey(row))];
    }

    private static readonly string[] NamingClasses = ["Blueprint", "DataTable", "DataRegistry"];

    private readonly ConcurrentDictionary<FAssetData, UObject?> _defaultObjects = new(ReferenceEqualityComparer.Instance);

    private UObject? LoadDefaultObject(FAssetData? asset) =>
        asset is null ? null : _defaultObjects.GetOrAdd(asset, ReadDefaultObject);

    private UObject? ReadDefaultObject(FAssetData asset)
    {
        var path = AbilityPresentationIndex.PackagePath(asset.ObjectPath);
        if (!_provider.TryLoadPackage(path, out var package)) return null;

        var exports = package.GetExports().ToArray();

        return exports.FirstOrDefault(e => e.Name.StartsWith("Default__", StringComparison.Ordinal))
            ?? exports.FirstOrDefault(e => e.Name.Equals(asset.AssetName.Text, StringComparison.OrdinalIgnoreCase))
            ?? exports.FirstOrDefault();
    }

    private static IReadOnlyList<T>? Empty<T>(IReadOnlyList<T> items) => items.Count == 0 ? null : items;

    private static string ClassName(string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        var dot = name.IndexOf('.');

        return dot < 0 ? name : name[..dot];
    }

    private SortedDictionary<string, IReadOnlyList<double?>>? Ranked(IEnumerable<string> rows)
    {
        var ranked = new SortedDictionary<string, IReadOnlyList<double?>>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            if (_constants.Lookup(row).Record is { Values.Length: > 1 } record) ranked[record.Key] = record.Values;
        }

        return ranked.Count == 0 ? null : ranked;
    }

    private IReadOnlyList<string> Bound(IReadOnlyList<CurveBinding> bindings) =>
    [
        .. bindings
            .Select(binding => binding.RowName)
            .Where(row => _constants.Lookup(row).Record is not null)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal),
    ];
}
