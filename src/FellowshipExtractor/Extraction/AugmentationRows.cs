using CUE4Parse.FileProvider;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Objects;

namespace FellowshipExtractor.Extraction;

public sealed record AugmentationRow(string DisplayName)
{
    public string? Description { get; init; }

    public string? DynamicText { get; init; }

    public string? CategoryTag { get; init; }

    public string? Category { get; init; }

    public int? MaxRank { get; init; }

    public int? RandomChance { get; init; }

    public int? Augmentation { get; init; }

    public string? AugmentationPath { get; init; }

    public bool NameFromAugmentation { get; init; }

    public string? IconPath { get; init; }

    public IReadOnlyList<RankRun>? Runs { get; init; }

    public IReadOnlyDictionary<string, Placeholder>? Placeholders { get; init; }
}

public sealed class AugmentationRows
{
    public const string RowStructure = "/Script/fellowship.CRItemTraitsDefinitionRow";
    public const string Table = "ItemTrait.ID";

    private const string TagField = "TraidID";
    private const string CategoryField = "TraitTags";
    private const string DisplayNameField = "DisplayName";
    private const string DescriptionField = "Description";
    private const string IconField = "TraitIcon";
    private const string MaxRankField = "MaxTraitRank";
    private const string RandomChanceField = "RandomChance";
    private const string AugmentationField = "Augmentation";
    private const string NameFromAugmentationField = "UseNameAndDescriptionFromAugmentation";

    private readonly Dictionary<string, AugmentationRow> _byTag = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, AugmentationRow> _byAugmentation = [];

    public int Count => _byTag.Count;

    public int BoundRuns { get; private set; }

    public int TotalRuns { get; private set; }

    public AugmentationRows(
        AbstractFileProvider provider,
        IReadOnlyList<FAssetData> assets,
        ConstantsTable constants,
        AugmentationIds augmentations,
        AugmentationCategoryNames categories)
    {
        var rows = new List<(string Tag, FStructFallback Row, string? Augmentation)>();

        foreach (var objectPath in TableFinder.ByRowStructure(assets, RowStructure))
        {
            if (!provider.TryLoadPackageObject<UDataTable>(
                AbilityPresentationIndex.PackagePath(objectPath), out var table)) continue;

            foreach (var (_, row) in table.RowMap)
            {
                if (PropertyWalk.GetString(row, TagField) is not { } tag) continue;
                if (!NamedByAugmentation(row) && PropertyWalk.GetString(row, DisplayNameField) is null) continue;

                rows.Add((tag, row, PropertyWalk.GetString(row, AugmentationField)));
            }
        }

        var scopes = Scopes(rows, constants);

        foreach (var (tag, row, augmentation) in rows)
        {
            var fromAugmentation = NamedByAugmentation(row);
            var granted = fromAugmentation ? Granted(provider, tag, augmentation) : null;
            var maxRank = PropertyWalk.AsOrdinal(PropertyWalk.Get(row, MaxRankField)?.GenericValue);
            var dynamic = fromAugmentation ? null : TraitDescriptions.Of(tag, row, maxRank, constants);

            var displayName = granted?.Name ?? PropertyWalk.GetString(row, DisplayNameField)
                ?? throw new InvalidOperationException(
                    $"{tag} sets {NameFromAugmentationField}, and neither {augmentation} nor the row has a " +
                    $"{DisplayNameField}.");

            var description = fromAugmentation
                ? granted!.Description
                : dynamic?.Text ?? PropertyWalk.GetText(row, DescriptionField);

            var runs = dynamic is null
                ? RankRuns.For(description, scopes.TryGetValue(tag, out var scope) ? scope : [])
                : dynamic.Runs;

            var categoryTag = PropertyWalk.GetString(row, CategoryField) is { Length: > 0 } category ? category : null;

            TotalRuns += runs?.Count ?? 0;
            BoundRuns += runs?.Count(run => run.Key is not null) ?? 0;

            var augmentationId = augmentations.For(augmentation);

            _byTag[tag] = new AugmentationRow(displayName)
            {
                Description = description,
                DynamicText = dynamic?.Template,
                CategoryTag = categoryTag,
                Category = categories.Label(categoryTag),
                MaxRank = maxRank,
                RandomChance = PropertyWalk.AsOrdinal(PropertyWalk.Get(row, RandomChanceField)?.GenericValue),
                Augmentation = augmentationId,
                AugmentationPath = augmentation,
                NameFromAugmentation = fromAugmentation,
                IconPath = PropertyWalk.GetString(row, IconField),
                Runs = runs,
                Placeholders = dynamic?.Placeholders,
            };
        }

        foreach (var augmentation in _byTag.Values)
        {
            if (augmentation.Augmentation is not { } pointed) continue;

            _byAugmentation.TryAdd(pointed, augmentation);
        }

        if (_byTag.Count == 0)
        {
            throw new InvalidOperationException(
                $"No table declares {RowStructure}, so every {Table} tag exports as a bare id with no name, no " +
                "text and no icon.");
        }
    }

    public AugmentationRow? ForTag(string tagName) => _byTag.GetValueOrDefault(tagName);

    public AugmentationRow? ForDynamicText(string text) => _byTag.Values.FirstOrDefault(row => row.DynamicText == text);

    public int MaxRank => _byTag.Values.Max(augmentation => augmentation.MaxRank ?? 0);

    public IEnumerable<AugmentationRow> All => _byTag.Values;

    public IReadOnlyDictionary<string, AugmentationRow> ByTag => _byTag;

    public AugmentationRow? ForAugmentation(int netId) => _byAugmentation.GetValueOrDefault(netId);

    private static bool NamedByAugmentation(FStructFallback row) =>
        PropertyWalk.Get(row, NameFromAugmentationField)?.GenericValue is true;

    private static Display Granted(AbstractFileProvider provider, string tag, string? augmentation)
    {
        if (augmentation is null ||
            !provider.TryLoadPackageObject<UObject>(AbilityPresentationIndex.PackagePath(augmentation), out var asset))
        {
            throw new InvalidOperationException(
                $"{tag} sets {NameFromAugmentationField}, and its {AugmentationField} {augmentation} does not load.");
        }

        return Display.From(null, asset);
    }

    private static Dictionary<string, IReadOnlyList<ConstantRecord>> Scopes(
        IReadOnlyList<(string Tag, FStructFallback Row, string? Augmentation)> rows, ConstantsTable constants)
    {
        var direct = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (tag, _, augmentation) in rows)
        {
            if (augmentation is null) continue;
            if (TuningNamespace.For(AbilityPresentationIndex.AssetName(augmentation), constants) is not { } scope)
            {
                continue;
            }

            direct[tag] = scope;
            claimed.Add(scope);
        }

        var scopes = new Dictionary<string, IReadOnlyList<ConstantRecord>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (tag, _, augmentation) in rows)
        {
            var scope = direct.GetValueOrDefault(tag)
                ?? (augmentation is null ? null : Trimmed(AbilityPresentationIndex.AssetName(augmentation), constants, claimed));

            if (scope is null) continue;

            scopes[tag] = [.. constants.AllUnder(scope)];
        }

        return scopes;
    }

    private static string? Trimmed(string assetName, ConstantsTable constants, HashSet<string> claimed)
    {
        var segments = assetName.Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2) return null;

        foreach (var start in (int[])[0, 1])
        {
            if (start == 1 && segments.Length <= 2) continue;

            var head = string.Join('.', segments[start..^1]);
            var last = segments[^1];

            while (Cut(last) is { } cut)
            {
                last = last[..cut];
                var candidate = $"{head}.{last}";

                if (constants.IsNamespace(candidate) && !claimed.Contains(candidate)) return candidate;
            }
        }

        return null;
    }

    private static int? Cut(string word)
    {
        for (var i = word.Length - 1; i > 0; i--)
        {
            if (char.IsUpper(word[i])) return i;
        }

        return null;
    }
}

public sealed class AugmentationCategoryNames
{
    public const string RowStructure = "/Script/fellowship.CRCraftingRecipe";

    private const string RecipeIdField = "RecipeID";
    private const string RecipeNameField = "RecipeName";
    private const string IdPrefix = "Crafting.Recipes.TraitTrees.Reroll";
    private const string IdSuffix = "Traits";
    private const string CategoryPrefix = "ItemTrait.TraitCategory.";

    private readonly Dictionary<string, string> _byCategory = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _byCategory.Count;

    public AugmentationCategoryNames(
        AbstractFileProvider provider,
        IReadOnlyList<FAssetData> assets,
        IReadOnlyDictionary<string, ItemSlotDefinition> slots,
        IReadOnlyList<ModifierTypeEntry> modifiers)
    {
        foreach (var modifier in modifiers)
        {
            if (modifier.Printed is not { } printed) continue;
            if (slots.GetValueOrDefault(modifier.Name)?.AugmentationPool is not [var pooled]) continue;
            if (!pooled.StartsWith(CategoryPrefix, StringComparison.OrdinalIgnoreCase)) continue;

            _byCategory[pooled[CategoryPrefix.Length..]] = printed;
        }

        foreach (var objectPath in TableFinder.ByRowStructure(assets, RowStructure))
        {
            if (!provider.TryLoadPackageObject<UDataTable>(
                AbilityPresentationIndex.PackagePath(objectPath), out var table)) continue;

            foreach (var (_, row) in table.RowMap)
            {
                if (PropertyWalk.GetString(row, RecipeIdField) is not { } id) continue;
                if (!id.StartsWith(IdPrefix, StringComparison.Ordinal)) continue;
                if (!id.EndsWith(IdSuffix, StringComparison.Ordinal)) continue;
                if (PropertyWalk.GetString(row, RecipeNameField) is not { } name) continue;

                var category = id[IdPrefix.Length..^IdSuffix.Length];
                var space = name.IndexOf(' ');

                _byCategory.TryAdd(category, space < 0 ? name : name[..space]);
            }
        }
    }

    public string? Label(string? categoryTag)
    {
        if (categoryTag is null || !categoryTag.StartsWith(CategoryPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var category = categoryTag[CategoryPrefix.Length..];
        return _byCategory.GetValueOrDefault(category) ?? category;
    }
}
