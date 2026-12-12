using Fellowship.SDK.Documents;

using Fellowship.Codex.Endpoints;
using Fellowship.Codex.Services;

namespace Fellowship.Codex.Models;

public static class SearchResults
{
    public static SearchResult From(EntityDocument document, ICodexViewService view) =>
        From(new SearchIndexService.Hit(document, 0), view);

    public static SearchResult From(SearchIndexService.Hit hit, ICodexViewService view)
    {
        var document = hit.Document;
        var type = EntityTypes.TypeOf(document);
        var item = document as ItemDocument;
        var tip = view.Tip(document);
        var address = hit.Removed is { } removal ? ExportTooltipEndpoint.Address(removal.Build, type, document.Id) : tip.Address;

        return new SearchResult(
            EntityTypes.Slug(type),
            PublicTypes.Label(type),
            document.Id,
            PublicTypes.NameOf(document),
            view.Icon(document),
            view.RarityName(document),
            view.Href(document),
            address,
            tip.Body,
            item?.Slot,
            item?.ArmorType?.ToString(),
            item?.Heroes?.Select(hero => hero.ToString()).ToArray(),
            hit.Former,
            hit.Removed?.RemovedIn);
    }
}
