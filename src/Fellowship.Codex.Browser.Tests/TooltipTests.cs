namespace Fellowship.Codex.Browser.Tests;

/// <summary>A hovered link's tooltip is drawn in the tooltip layer, under the page's Content-Security-Policy.</summary>
[Collection(Browsing.Name)]
public sealed class TooltipTests(Site site)
{
    private const string Layer = "document.getElementById('cx-tip')";

    [Theory]
    [InlineData("/effect/2719")]
    [InlineData("/talent/209/sword-board")]
    public async Task A_hovered_link_has_its_tooltip(string address)
    {
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();

        var failures = new List<string>();
        page.PageError += (_, error) => failures.Add(error);
        page.Console += (_, message) =>
        {
            if (message.Text.Contains("Content Security Policy", StringComparison.OrdinalIgnoreCase)) failures.Add(message.Text);
        };

        await page.GotoAsync(address);

        await page.Locator("a[data-tip]:visible").First.HoverAsync();

        await page.WaitForFunctionAsync(
            $"() => [...({Layer}?.shadowRoot?.children ?? [])].some(child => child.localName !== 'style' && child.textContent.trim().length > 0)");

        Assert.Equal("style", await page.EvaluateAsync<string>($"() => {Layer}.shadowRoot.firstElementChild.localName"));
        Assert.False(await page.EvaluateAsync<bool>($"() => {Layer}.hidden"));
        Assert.Empty(failures);
    }
}
