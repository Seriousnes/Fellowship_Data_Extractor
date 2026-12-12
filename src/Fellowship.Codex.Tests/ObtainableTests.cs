using Microsoft.Extensions.Logging.Abstractions;

namespace Fellowship.Codex.Tests;

[Collection(Corpus.Name)]
public sealed class ObtainableTests(Export export)
{
    private readonly SearchIndexService index = new(export.Store, export.History, NullLogger<SearchIndexService>.Instance);

    private IReadOnlyList<ItemDocument> Items => [.. export.Store.Entities.OfType<ItemDocument>()];

    private static bool Unobtainable(ItemDocument item) =>
        item.EnabledInGame is false || PublicTypes.DisplayNameOf(item) is null;

    private IReadOnlyList<ItemDocument> Disabled =>
    [
        .. Items.Where(item => item.EnabledInGame is false && PublicTypes.DisplayNameOf(item) is not null),
    ];

    private CodexResults Run(IReadOnlyDictionary<FlagType, bool> flags) =>
        new CodexSearchService(export.Store, export.View.Codex, index).Run(new CodexQuery
        {
            Types = [EntityType.Item],
            Flags = flags,
            PageSize = int.MaxValue,
        });

    [Fact]
    public void The_export_has_named_items_disabled_in_game() => Assert.NotEmpty(Disabled);

    [Fact]
    public void An_item_list_shows_only_obtainable_items_by_default()
    {
        var shown = Run(new Dictionary<FlagType, bool>());

        Assert.Equal(Items.Count(item => !Unobtainable(item)), shown.Total);
        Assert.Contains(FlagType.Unobtainable, shown.Flagged);
    }

    [Fact]
    public void Showing_unobtainable_and_unnamed_items_lists_every_item()
    {
        var shown = Run(new Dictionary<FlagType, bool> { [FlagType.Unobtainable] = true, [FlagType.Unnamed] = true });

        Assert.Equal(Items.Count, shown.Total);
    }

    [Fact]
    public void Showing_unobtainable_items_adds_the_named_items_disabled_in_game()
    {
        var shown = Run(new Dictionary<FlagType, bool> { [FlagType.Unobtainable] = true });

        Assert.Equal(Items.Count(item => PublicTypes.DisplayNameOf(item) is not null), shown.Total);
    }

    [Fact]
    public void Showing_unnamed_items_adds_the_enabled_items_with_no_name()
    {
        var shown = Run(new Dictionary<FlagType, bool> { [FlagType.Unnamed] = true });

        Assert.Equal(Items.Count(item => item.EnabledInGame is not false), shown.Total);
    }

    [Fact]
    public void The_unobtainable_flag_set_to_no_is_the_default_list() =>
        Assert.Equal(
            Run(new Dictionary<FlagType, bool>()).Total,
            Run(new Dictionary<FlagType, bool> { [FlagType.Unobtainable] = false }).Total);

    [Fact]
    public void A_name_search_reaches_no_disabled_item()
    {
        var suggestions = new SuggestionService(index, export.View);
        var name = PublicTypes.DisplayNameOf(Disabled[0])!;

        Assert.DoesNotContain(
            suggestions.For(name, "item", SuggestionService.MaximumLimit).Results,
            hit => export.Store.All(EntityType.Item, hit.Id).All(item => item is ItemDocument { EnabledInGame: false }));
    }
}
