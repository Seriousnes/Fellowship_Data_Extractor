using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

using Fellowship.SDK.Documents;

using Fellowship.Codex.Models;
using Fellowship.Codex.Services;

namespace Fellowship.Codex.Endpoints;

public static class Cards
{
    public const string Prefix = "og";

    private const string Version = "v";

    public static string Address(ICodexViewService ui, EntityDocument document, string? search, string? hero, string build)
    {
        var query = new Dictionary<string, StringValues>(QueryHelpers.ParseQuery(search), StringComparer.OrdinalIgnoreCase);

        query.Remove(QueryKeys.Key(ReadingParameter.Hero));
        if (hero is not null) query[QueryKeys.Key(ReadingParameter.Hero)] = hero;
        query[Version] = build;

        return QueryHelpers.AddQueryString($"/{Prefix}{ui.Path(document)}.png", query);
    }

    public static IEndpointRouteBuilder MapCards(this IEndpointRouteBuilder app)
    {
        app.MapGet($"/{Prefix}/{{slug}}/{{id:int}}/{{named}}.png", Get)
            .Serve()
            .ExcludeFromDescription();

        return app;
    }

    private static async Task<IResult> Get(
        string slug,
        int id,
        string named,
        HttpContext http,
        IEntityStoreService store,
        IExportHistoryService history,
        ICardService cards,
        CancellationToken cancellationToken)
    {
        var raw = QueryHelpers.ParseQuery(http.Request.QueryString.Value);
        raw.Remove(Version);

        if (PageAddress.Find(slug, id, named, raw, store, history) is not { } page) return Results.NotFound();

        var card = await cards.Card(page.Document, PageQuery.Read(raw, store, page.Hero, page.Document));

        return Results.File(await cards.Render(card, cancellationToken), "image/png");
    }
}
