using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

using Fellowship.SDK.Client;

using Fellowship.Codex.Services;

namespace Fellowship.Codex.Endpoints;

/// <summary>
/// Tooltips for <c>cdn/js/tooltips.js</c>, the script other sites load. The address is an entity page's path
/// and query under <c>/embed</c>, so a link to a crafted item has that item's tooltip. The request is a GET with no added
/// header, so a browser sends it to another origin with no preflight and keeps the response.
/// </summary>
public static class EmbeddedTooltips
{
    public const string Prefix = "embed";

    /// <summary>The query key of <see cref="ItemTooltipRequest.Mobile"/>. An entity page has no such parameter.</summary>
    private const string Mobile = "mobile";

    private static readonly string Cached =
        new CacheControlHeaderValue { Public = true, MaxAge = TimeSpan.FromHours(1) }.ToString();

    public static IEndpointRouteBuilder MapEmbeddedTooltips(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup($"/{Prefix}/{{slug}}/{{id:int}}")
            .Serve()
            .RequireCors(Serving.Origins)
            .ExcludeFromDescription();

        group.MapGet($"/{CodexAddresses.TooltipSegment}", (
                string slug, int id, HttpContext http,
                IEntityStoreService store, IExportHistoryService history, ICodexViewService ui, ITooltipService tooltips) =>
            Get(slug, id, null, http, store, history, ui, tooltips));

        group.MapGet($"/{{named}}/{CodexAddresses.TooltipSegment}", Get);

        return app;
    }

    private static async Task<IResult> Get(
        string slug,
        int id,
        string? named,
        HttpContext http,
        IEntityStoreService store,
        IExportHistoryService history,
        ICodexViewService ui,
        ITooltipService tooltips)
    {
        var raw = QueryHelpers.ParseQuery(http.Request.QueryString.Value);

        if (PageAddress.Find(slug, id, named, raw, store, history) is not { } page) return Results.NotFound();

        var query = PageQuery.Read(raw, store, page.Hero, page.Document) with
        {
            Hero = store.Hero(page.Hero)?.Name ?? ui.Reading(page.Document),
            Mobile = bool.TryParse(raw.GetValueOrDefault(Mobile).FirstOrDefault(), out var mobile) && mobile,
        };

        // Set ahead of the response's start, so the output cache stores it with the response.
        http.Response.Headers.CacheControl = Cached;

        return page.Removal is { } removal
            ? await tooltips.Get(page.Type, id, removal.Build, query, Origins.Of(http))
            : await tooltips.Get(page.Type, id, query, Origins.Of(http));
    }
}
