using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;

using Fellowship.SDK.Client;

namespace Fellowship.Codex.Tests;

[Collection(Admin.Name)]
public partial class PageMetaTests(AdminHost host)
{
    private const string Talent = "/talent/209/sword-board";

    private async Task<string> PageAsync(string path)
    {
        var client = host.Client();

        // The catalogue filter gate answers a filtered page only for a browser that ran its script.
        client.DefaultRequestHeaders.Add("Cookie", $"{CatalogueFilterGate.Cookie}=1");

        return await client.GetStringAsync(path, TestContext.Current.CancellationToken);
    }

    private static string Only(Regex pattern, string page) =>
        WebUtility.HtmlDecode(Assert.Single(pattern.Matches(page)).Groups["value"].Value);

    [Fact]
    public async Task The_first_page_under_each_sitemap_segment_has_its_own_title_description_and_canonical_address()
    {
        var paths = Sitemap.Urls(host.Factory.Services)
            .GroupBy(url => string.Join('/', url.Path.Split('/').Take(url.Path.StartsWith("/tools", StringComparison.Ordinal) ? 3 : 2)))
            .Select(group => group.First().Path)
            .Append("/tools/talents/elarion")
            .Append("/tools/attunement-trees/weapon")
            .ToList();

        var titles = new HashSet<string>(StringComparer.Ordinal);
        var descriptions = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in paths)
        {
            var page = await PageAsync(path);

            Assert.True(titles.Add(Only(Title(), page)), $"{path} has the title of another page.");
            Assert.True(descriptions.Add(Only(Description(), page)), $"{path} has the description of another page.");
            Assert.Equal(new Uri(CodexAddresses.Origin, path).AbsoluteUri, Only(Canonical(), page));
        }
    }

    [Theory]
    [InlineData("/items?type=mount", "/items")]
    [InlineData("/search?q=sword", "/search")]
    [InlineData(Talent + "?state=1", Talent)]
    public async Task A_page_with_a_query_names_the_page_without_it(string path, string canonical)
    {
        Assert.Equal(new Uri(CodexAddresses.Origin, canonical).AbsoluteUri, Only(Canonical(), await PageAsync(path)));
    }

    [Fact]
    public async Task An_entity_page_keeps_its_link_preview()
    {
        var page = await PageAsync(Talent);

        Assert.Contains("<meta property=\"og:title\" content=\"Sword &amp; Board\"", page);
        Assert.Single(PreviewImage().Matches(page));
        Assert.Contains("summary_large_image", page);
    }

    [Fact]
    public async Task Structured_data_names_the_site_and_each_crumb()
    {
        using var site = JsonDocument.Parse(Assert.Single(Data().Matches(await PageAsync("/"))).Groups["value"].Value);
        using var trail = JsonDocument.Parse(Assert.Single(Data().Matches(await PageAsync(Talent))).Groups["value"].Value);

        Assert.Equal("WebSite", site.RootElement.GetProperty("@type").GetString());

        var crumbs = trail.RootElement.GetProperty("itemListElement").EnumerateArray().ToList();

        Assert.Equal(["Database", "Talents", "Sword & Board"], crumbs.Select(crumb => crumb.GetProperty("name").GetString()));
        Assert.Equal([1, 2, 3], crumbs.Select(crumb => crumb.GetProperty("position").GetInt32()));
        Assert.False(crumbs[^1].TryGetProperty("item", out _));
    }

    [GeneratedRegex("<title>(?<value>[^<]+)</title>")]
    private static partial Regex Title();

    [GeneratedRegex("""<meta name="description" content="(?<value>[^"]+)"\s*/?>""")]
    private static partial Regex Description();

    [GeneratedRegex("""<link rel="canonical" href="(?<value>[^"]+)"\s*/?>""")]
    private static partial Regex Canonical();

    [GeneratedRegex("""<meta property="og:image" """)]
    private static partial Regex PreviewImage();

    [GeneratedRegex("""<script type="application/ld\+json">(?<value>.*?)</script>""", RegexOptions.Singleline)]
    private static partial Regex Data();
}
