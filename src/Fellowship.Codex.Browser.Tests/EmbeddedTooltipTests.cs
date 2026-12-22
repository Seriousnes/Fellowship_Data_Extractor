using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Fellowship.Codex.Browser.Tests;

/// <summary><c>cdn/js/tooltips.js</c> on a page of another origin.</summary>
[Collection(Browsing.Name)]
public sealed class EmbeddedTooltipTests(Site site)
{
    private const string Layer = "document.querySelector('fellowship-codex-tooltip')";

    private const string Drawn = $"() => {Layer}?.hidden === false && {Layer}.shadowRoot.textContent.includes('Sword & Board')";

    private const string Clear = $"() => {Layer}.hidden";

    private static string Script()
    {
        for (var here = new DirectoryInfo(AppContext.BaseDirectory); here is not null; here = here.Parent)
        {
            var script = Path.Combine(here.FullName, "cdn", "js", "tooltips.js");

            if (File.Exists(script)) return script;
        }

        throw new InvalidOperationException("No cdn/js/tooltips.js above the test binary.");
    }

    [Fact]
    public async Task A_link_to_an_entity_has_its_tooltip_on_hover_and_on_focus()
    {
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();

        var requested = new List<string>();
        page.Request += (_, request) =>
        {
            if (request.Url.Contains("/embed/", StringComparison.Ordinal)) requested.Add(request.Url);
        };

        // A server of its own, because Chromium lets no intercepted page load from a loopback address.
        var guide = $$"""
            <!DOCTYPE html>
            <style>* { border: 5px solid red !important; display: inline !important }</style>
            <p><a id="other" href="https://example.com/talent/209/sword-board">Elsewhere</a></p>
            <p><a id="hero" href="{{site.Root}}hero/1/hero">Hero</a></p>
            <p><a id="talent" href="{{site.Root}}talent/209/sword-board">Sword</a></p>
            <script src="/tooltips.js" data-codex="{{site.Root}}" async></script>
            """;

        await using var server = WebApplication.CreateSlimBuilder().Build();
        server.Urls.Add("http://127.0.0.1:0");
        server.MapGet("/", () => Results.Content(guide, "text/html"));
        server.MapGet("/tooltips.js", () => Results.File(Script(), "text/javascript"));
        await server.StartAsync(TestContext.Current.CancellationToken);

        await page.GotoAsync(server.Urls.First());
        await page.WaitForFunctionAsync("() => window.fellowshipCodexTooltips");

        await page.HoverAsync("#talent");
        await page.WaitForFunctionAsync(Drawn);
        Assert.Equal("0px", await page.EvaluateAsync<string>($"() => getComputedStyle({Layer}).borderTopWidth"));

        await page.HoverAsync("#other");
        await page.WaitForFunctionAsync(Clear);
        await page.HoverAsync("#hero");

        await page.FocusAsync("#hero");
        await page.Keyboard.PressAsync("Tab");
        await page.WaitForFunctionAsync(Drawn);
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForFunctionAsync(Clear);

        Assert.Equal($"{site.Root}embed/talent/209/sword-board/tooltip", Assert.Single(requested));
    }
}
