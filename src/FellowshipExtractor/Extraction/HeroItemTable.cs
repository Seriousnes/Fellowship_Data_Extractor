using CUE4Parse.FileProvider;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Objects;

namespace FellowshipExtractor.Extraction;

public sealed record HeroItem
{
    public string? DisplayName { get; init; }

    public string? Slot { get; init; }

    public string? ArmorType { get; init; }

    public required IReadOnlyList<StatSlot> Stats { get; init; }


    public required IReadOnlyList<string> Heroes { get; init; }

    public bool UniqueEquipped { get; init; }

    public string? Rarity { get; init; }

    public string? IconPath { get; init; }

    public required IReadOnlyList<string> Tags { get; init; }

    public int? DefaultItemLevel { get; init; }

    public bool EnabledInGame { get; init; }
}

public sealed class HeroItemTable
{
    public const string RowStructure = "/Script/fellowship.CRHeroItemDataRow";

    private const string TagPrefix = "ItemID.HeroItem.";
    private const string StatEnumPrefix = "ECRItemStat::";
    private const string StaminaStat = "Stamina";
    private const string NoneValue = "None";
    private const string OverrideFlagField = "OverrideRarity";
    private const string OverrideRarityField = "ItemRarityOverride";
    private const string TagsField = "Tags";
    private const string DefaultsField = "DefaultItemForHeroes";
    private const string EnabledField = "EnabledInGame";

    private readonly Dictionary<string, HeroItem> _byTag = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _primaryStatByHero = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<StatSlot>> _templateCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly AbstractFileProvider _provider;
    private readonly ArmorTypes _armor;
    public const string UniqueField = "IsUniqueEquippable";

    private readonly ItemSlotNames _slots;
    private readonly VisualCollections _visuals;
    private readonly RarityNames _rarities;

    public int Count => _byTag.Count;

    public IReadOnlyDictionary<string, HeroItem> Rows => _byTag;

    public IReadOnlyDictionary<string, string> PrimaryStatByHero => _primaryStatByHero;

    public IReadOnlySet<string> ArmoredSlots { get; }

    public HeroItemTable(
        AbstractFileProvider provider,
        IReadOnlyList<FAssetData> assets,
        ArmorTypes armor,
        ItemSlotNames slots,
        VisualCollections visuals,
        RarityNames rarities)
    {
        _provider = provider;
        _armor = armor;
        _slots = slots;
        _visuals = visuals;
        _rarities = rarities;

        var statsByHero = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var objectPath in TableFinder.ByRowStructure(assets, RowStructure))
        {
            if (!provider.TryLoadPackageObject<UDataTable>(
                AbilityPresentationIndex.PackagePath(objectPath), out var table)) continue;

            foreach (var (rowName, row) in table.RowMap)
            {
                var heroes = HeroesOf(row);
                var primary = Template(row, "PrimaryStatsWeightsTemplate", primaryPool: true);

                foreach (var hero in heroes)
                {
                    if (!statsByHero.TryGetValue(hero, out var seen))
                    {
                        statsByHero[hero] = seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    }

                    foreach (var slot in primary) seen.Add(slot.Stat);
                }

                _byTag.TryAdd(TagPrefix + rowName.Text, Read(row, heroes, primary));
            }
        }

        ResolvePrimaryStats(statsByHero);

        ArmoredSlots = _byTag.Values
            .Where(item => item is { Slot: not null, ArmorType: not null })
            .Select(item => item.Slot!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public HeroItem? Find(string tagName) => _byTag.GetValueOrDefault(tagName);

    private HeroItem Read(FStructFallback row, IReadOnlyList<string> heroes, IReadOnlyList<StatSlot> primary)
    {
        var slot = Slot(row);

        return new HeroItem
        {
            DisplayName = PropertyWalk.GetString(row, "DisplayName"),
            Slot = slot?.Shipped,
            ArmorType = _armor.Label(PropertyWalk.Get(row, "ArmorType")?.GenericValue),
            Stats = [.. primary, .. Template(row, "SecondaryStatsWeightsTemplate", primaryPool: false)],
            Heroes = heroes,
            UniqueEquipped = PropertyWalk.Get(row, UniqueField)?.GenericValue is true,
            Rarity = Rarity(row),
            IconPath = Icon(row, slot?.Type),
            Tags = PropertyWalk.GetTags(row, TagsField) ?? [],
            DefaultItemLevel = DefaultLevel(row),
            EnabledInGame = PropertyWalk.Get(row, EnabledField)?.GenericValue is not false,
        };
    }

    private static int? DefaultLevel(FStructFallback row)
    {
        if (PropertyWalk.Get(row, DefaultsField)?.GenericValue is not UScriptMap defaults) return null;

        foreach (var (_, value) in defaults.Properties)
        {
            if (PropertyWalk.AsOrdinal(value?.GenericValue) is { } level) return level;
        }

        return null;
    }

    private string? Rarity(FStructFallback row)
    {
        var declared = PropertyWalk.Get(row, OverrideFlagField)?.GenericValue is true
            ? PropertyWalk.AsOrdinal(PropertyWalk.Get(row, OverrideRarityField)?.GenericValue)
            : null;

        return _rarities.Label(declared ?? _rarities.Tiers.First());
    }

    private static List<string> HeroesOf(FStructFallback row)
    {
        var heroes = new List<string>();

        foreach (var tag in PropertyWalk.GetTags(row, "ItemExclusiveForHeroes") ?? [])
        {
            Add(tag);
        }

        if (PropertyWalk.Get(row, DefaultsField)?.GenericValue is UScriptMap defaults)
        {
            foreach (var (key, _) in defaults.Properties) Add(PropertyWalk.AsString(key?.GenericValue));
        }

        return heroes;

        void Add(string? tag)
        {
            if (tag is null) return;
            if (!tag.StartsWith(HeroVariants.HeroTagPrefix, StringComparison.OrdinalIgnoreCase)) return;

            var codename = HeroNames.LastSegment(tag);
            if (!heroes.Contains(codename, StringComparer.OrdinalIgnoreCase)) heroes.Add(codename);
        }
    }

    private IReadOnlyList<StatSlot> Template(FStructFallback row, string field, bool primaryPool)
    {
        if (PropertyWalk.GetString(row, field) is not { } path) return [];
        if (_templateCache.TryGetValue(path, out var cached)) return cached;

        var stats = new List<StatSlot>();

        if (_provider.TryLoadPackageObject<UObject>(AbilityPresentationIndex.PackagePath(path), out var template) &&
            PropertyWalk.Get(template, "StatsWeights")?.GenericValue is UScriptMap weights)
        {
            foreach (var (key, value) in weights.Properties)
            {
                if (PropertyWalk.AsString(key?.GenericValue) is not { } stat) continue;

                var name = stat.StartsWith(StatEnumPrefix, StringComparison.Ordinal)
                    ? stat[StatEnumPrefix.Length..]
                    : stat;

                stats.Add(new StatSlot(name, (int)(PropertyWalk.AsNumber(value?.GenericValue) ?? 0))
                {
                    Kind = primaryPool && !name.Equals(StaminaStat, StringComparison.OrdinalIgnoreCase)
                        ? SlotKinds.Primary
                        : SlotKinds.Fixed,
                });
            }
        }

        return _templateCache[path] = stats;
    }

    private SlotName? Slot(FStructFallback row) =>
        PropertyWalk.AsOrdinal(PropertyWalk.Get(row, "HeroItemType")?.GenericValue) is { } ordinal
            ? _slots.ByOrdinal(ordinal)
            : null;

    private string? Icon(FStructFallback row, string? slot)
    {
        var texture = PropertyWalk.GetString(row, "ItemIconTexture");

        if (slot is null) return texture;
        if (PropertyWalk.GetString(row, "VisualCollection") is not { } collectionPath) return texture;

        var variation = (int)(PropertyWalk.AsNumber(
            PropertyWalk.Get(row, "VisualCollectionSkinVariationIndex")?.GenericValue) ?? 0);

        return _visuals.Icon(collectionPath, variation, slot) ?? texture;
    }

    private void ResolvePrimaryStats(Dictionary<string, HashSet<string>> statsByHero)
    {
        if (statsByHero.Count == 0) return;

        var shared = new HashSet<string>(statsByHero.Values.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var stats in statsByHero.Values) shared.IntersectWith(stats);

        foreach (var (hero, stats) in statsByHero)
        {
            var own = stats.Where(stat => !shared.Contains(stat)).ToArray();
            if (own.Length == 1) _primaryStatByHero[hero] = own[0];
        }
    }

    private static string? Name(string? value) =>
        string.IsNullOrEmpty(value) || value.Equals(NoneValue, StringComparison.Ordinal) ? null : value;
}
