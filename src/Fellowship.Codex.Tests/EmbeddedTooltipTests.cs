using System.Net;
using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;

namespace Fellowship.Codex.Tests;

[Collection(Admin.Name)]
public class EmbeddedTooltipTests(AdminHost host)
{
    private const string Talent = "/talent/209/sword-board";

    private IEntityStoreService Store => host.Factory.Services.GetRequiredService<IEntityStoreService>();

    private ICodexViewService Ui => host.Factory.Services.GetRequiredService<ICodexViewService>();

    private async Task<HttpResponseMessage> GetAsync(string address)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Add("Origin", "https://guide.example");

        return await host.Client().SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<string> ReadAsync(string address)
    {
        using var response = await GetAsync(address);

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{address} answered {(int)response.StatusCode}.");

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("/embed/talent/209/tooltip")]
    [InlineData("/embed" + Talent + "/tooltip")]
    public async Task Another_origin_reads_and_keeps_the_tooltip(string address)
    {
        // The second response is from the output cache, and has the same headers.
        for (var time = 0; time < 2; time++)
        {
            using var response = await GetAsync(address);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("*", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
            Assert.True(response.Headers.CacheControl is { Public: true, MaxAge.TotalSeconds: > 0 });
            Assert.Contains(
                "Sword &amp; Board",
                await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task The_page_query_changes_the_tooltip()
    {
        var item = Store.Entities.OfType<ItemDocument>()
            .First(each => each is { ItemLevel: not null, Stats.Count: > 0, Slot: "Chest" });
        var page = $"/embed{Ui.Path(item)}/tooltip";

        Assert.NotEqual(await ReadAsync($"{page}?itemLevel=200"), await ReadAsync($"{page}?itemLevel=300"));
    }

    [Fact]
    public async Task The_page_query_has_the_armor_of_the_tooltip()
    {
        const string Address = "/embed/item/5898/tooltip?hero=Mara";

        Assert.DoesNotContain("+968 Armor", Text(await ReadAsync(Address)));
        Assert.Contains("+968 Armor", Text(await ReadAsync($"{Address}&armor=968")));
    }

    [Fact]
    public async Task The_mobile_tooltip_has_a_close_button_and_a_link_to_the_page()
    {
        Assert.DoesNotContain("data-dismiss", await ReadAsync($"/embed{Talent}/tooltip"));

        var mobile = await ReadAsync($"/embed{Talent}/tooltip?mobile=true");

        Assert.Contains("data-dismiss", mobile);
        Assert.Contains("class=\"open\"", mobile);
    }

    private static string Text(string html) =>
        Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")), @"\s+", " ");

    [Fact]
    public async Task One_entity_of_each_listed_type_has_a_tooltip_at_its_page_address()
    {
        foreach (var entity in Store.Entities.Where(PublicTypes.IsListed).DistinctBy(EntityTypes.TypeOf))
        {
            Assert.NotEmpty(await ReadAsync($"/embed{Ui.Path(entity)}/tooltip"));
        }
    }

    [Fact]
    public async Task An_entity_with_a_reading_per_hero_has_a_tooltip_with_and_without_the_hero()
    {
        var entity = Store.Entities.First(each =>
            PublicTypes.IsListed(each) && Store.All(EntityTypes.TypeOf(each), each.Id).Count > 1);

        Assert.NotEmpty(await ReadAsync($"/embed{Ui.Path(entity)}/tooltip"));
        Assert.NotEmpty(await ReadAsync($"/embed{Ui.Path(entity)}/tooltip?hero={Ui.Reading(entity)}"));
        Assert.NotEmpty(await ReadAsync($"/embed{Ui.Path(entity)}/tooltip?hero=nobody"));
    }

    [Fact]
    public async Task An_entity_removed_from_the_build_keeps_its_tooltip()
    {
        var history = host.Factory.Services.GetRequiredService<IExportHistoryService>();
        var notes = host.Factory.Services.GetRequiredService<IPatchNotesService>();

        var (key, type) = notes.Builds
            .SelectMany(build => notes.Of(build)!.Notes)
            .Where(note => EntityTypes.TryParse(note.Key.Slug, out var named) && PublicTypes.IsListed(named))
            .Select(note => (note.Key, Type: EntityTypes.TryParse(note.Key.Slug, out var named) ? named : default))
            .First(pair => history.Removed(pair.Type, pair.Key.Id) is not null);

        Assert.NotEmpty(await ReadAsync($"/embed/{EntityTypes.Slug(type)}/{key.Id}/tooltip"));
    }

    [Theory]
    [InlineData("/embed/talent/999999/tooltip")]
    [InlineData("/embed/nothing/1/tooltip")]
    [InlineData("/embed/hero/1/tooltip")]
    public async Task An_address_with_no_tooltip_is_a_404(string address)
    {
        using var response = await GetAsync(address);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
