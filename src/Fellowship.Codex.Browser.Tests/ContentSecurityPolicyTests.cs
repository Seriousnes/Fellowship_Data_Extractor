namespace Fellowship.Codex.Browser.Tests;

/// <summary>A page draws in full under its Content-Security-Policy, with nothing refused.</summary>
[Collection(Browsing.Name)]
public sealed class ContentSecurityPolicyTests(Site site)
{
    [Theory]
    [InlineData($"/{ApiDocument.Ui}/index.html", ".swagger-ui .opblock")]
    [InlineData("/", ".cx-menus")]
    [InlineData("/effect/2719", ".cx-entity-details")]
    public async Task A_page_draws_with_nothing_refused(string address, string drawn)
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
        await page.Locator(drawn).First.WaitForAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        Assert.Empty(failures);
    }
}
