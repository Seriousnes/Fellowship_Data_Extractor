namespace Fellowship.Codex.Browser.Tests;

/// <summary>An entity with no icon has the unknown icon in its slot.</summary>
[Collection(Browsing.Name)]
public sealed class UnknownIconTests(Site site)
{
    [Fact]
    public async Task An_entity_with_no_icon_has_the_unknown_icon()
    {
        var effect = site.Store.Entities.OfType<EffectDocument>().First(effect => effect.Icon is null && effect.Name is not null);

        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();

        await page.GotoAsync($"/effect/{effect.Id}");

        var icon = page.Locator(".cx-entity-name-icon .fx-slot img.unknown");
        await icon.WaitForAsync();

        Assert.Equal(site.Ui.Chrome.UnknownIcon, await icon.GetAttributeAsync("src"));
        Assert.True(await icon.EvaluateAsync<bool>("async img => { await img.decode(); return img.naturalWidth > 0; }"));
    }
}
