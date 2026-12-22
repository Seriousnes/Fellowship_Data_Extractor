using System.Text.RegularExpressions;

using Fellowship.Codex.Usage;

namespace Fellowship.Codex.Tests;

[Collection(Admin.Name)]
public partial class ContentSecurityPolicyTests(AdminHost host)
{
    private const string Header = "Content-Security-Policy";

    private static readonly string[] Unsafe = ["'unsafe-inline'", "'unsafe-hashes'", "'unsafe-eval'"];

    private static async Task<(string Policy, string Body)> GetAsync(HttpClient client, string path)
    {
        var cancellation = TestContext.Current.CancellationToken;

        using var response = await client.GetAsync(path, cancellation);

        Assert.True(response.Headers.TryGetValues(Header, out var values), $"{path} has no {Header} header.");

        return (Assert.Single(values), await response.Content.ReadAsStringAsync(cancellation));
    }

    /// <summary>Text of each inline script, with no <c>src</c> and no data block type.</summary>
    public static IEnumerable<string> InlineScripts(string body) =>
        InlineScript().Matches(body).Select(match => match.Groups["text"].Value);

    /// <summary>
    /// Fails on a <c>script-src</c> source that runs script text from the page: an unsafe keyword, a scheme
    /// alone or a wildcard. Without <c>script-src</c> the source list is <c>default-src</c>.
    /// </summary>
    internal static void AssertRunsNoPageText(string policy)
    {
        var directive = Directives(policy).Any(each => each.StartsWith("script-src ", StringComparison.Ordinal))
            ? Directive(policy, "script-src")
            : Directive(policy, "default-src");

        foreach (var source in directive.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            Assert.False(Unsafe.Contains(source), $"{source} runs script text from the page.");
            Assert.DoesNotContain("*", source);
            Assert.False(source.EndsWith(':'), $"{source} names a scheme alone.");
        }
    }

    /// <summary>
    /// Fails unless the policy has <c>default-src</c> and each directive with no fallback to it, and each
    /// directive has a source.
    /// </summary>
    internal static void AssertDefinesNoFallbackDirectives(string policy)
    {
        foreach (var directive in Directives(policy))
        {
            Assert.True(directive.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 1, $"{directive} has no source.");
        }

        Assert.Equal("default-src 'self'", Directive(policy, "default-src"));
        Assert.Equal("frame-ancestors 'none'", Directive(policy, "frame-ancestors"));
        Assert.Equal("form-action 'self'", Directive(policy, "form-action"));
        Assert.Equal("base-uri 'self'", Directive(policy, "base-uri"));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/items")]
    [InlineData("/talent/209/sword-board")]
    [InlineData("/api/catalog")]
    [InlineData("/css/codex.css")]
    [InlineData("/js/codex.js")]
    [InlineData("/swagger/index.html")]
    [InlineData(ApiDocument.Route)]
    [InlineData("/talent/999999/none")]
    [InlineData("/items?armorType=Plate")]
    public async Task Every_response_has_the_policy(string path)
    {
        var (policy, _) = await GetAsync(host.Client(), path);

        AssertDefinesNoFallbackDirectives(policy);
        AssertRunsNoPageText(policy);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/items")]
    [InlineData("/talent/209/sword-board")]
    [InlineData("/swagger/index.html")]
    public async Task A_page_has_no_inline_script(string path)
    {
        var (_, body) = await GetAsync(host.Client(), path);

        Assert.Empty(InlineScripts(body));
        Assert.Empty(EventHandler().Matches(body));
        Assert.Empty(ScriptAddress().Matches(body));
    }

    [Fact]
    public async Task The_admin_page_has_the_policy_and_no_inline_script()
    {
        var (policy, body) = await GetAsync(host.Client(AdminHost.Owner), UsageRoutes.Admin);

        AssertDefinesNoFallbackDirectives(policy);
        AssertRunsNoPageText(policy);
        Assert.Empty(InlineScripts(body));
        Assert.Empty(EventHandler().Matches(body));
    }

    [Fact]
    public async Task The_fixed_page_policy_has_the_hash_of_its_script()
    {
        var (policy, body) = await GetAsync(host.Client(), "/items?armorType=Plate");

        var script = Assert.Single(InlineScripts(body));

        Assert.Contains(ContentSecurityPolicy.Hash(script), Directive(policy, "script-src"));
        AssertDefinesNoFallbackDirectives(policy);
        AssertRunsNoPageText(policy);
    }

    [Fact]
    public void Each_gate_policy_runs_no_page_text()
    {
        AssertRunsNoPageText(ContentSecurityPolicy.Gate(CatalogueFilterGate.CookieScript, challenge: false));
        AssertRunsNoPageText(ContentSecurityPolicy.Gate(CatalogueFilterGate.ChallengeScript, challenge: true));
    }

    [Fact]
    public void Each_gate_policy_defines_each_directive_with_no_fallback()
    {
        AssertDefinesNoFallbackDirectives(ContentSecurityPolicy.Gate(CatalogueFilterGate.CookieScript, challenge: false));
        AssertDefinesNoFallbackDirectives(ContentSecurityPolicy.Gate(CatalogueFilterGate.ChallengeScript, challenge: true));
    }

    [Fact]
    public void A_hash_is_of_the_text_the_browser_parses()
    {
        Assert.Equal(ContentSecurityPolicy.Hash("a\nb\nc"), ContentSecurityPolicy.Hash("a\r\nb\rc"));
    }

    [Fact]
    public async Task The_page_policy_names_the_KaTeX_script_codex_js_loads()
    {
        var (policy, body) = await GetAsync(host.Client(), "/js/codex.js");

        Assert.Equal(ContentSecurityPolicy.Katex, KatexFolder().Match(body).Groups["folder"].Value);
        Assert.Contains("integrity: KATEX_SCRIPT", body);

        var scripts = Directive(policy, "script-src").Split(' ').Skip(1);

        Assert.Equal(["'self'", ContentSecurityPolicy.KatexScript], scripts);
    }

    internal static string Directive(string policy, string name) =>
        Directives(policy).Single(directive => directive.StartsWith($"{name} ", StringComparison.Ordinal));

    private static string[] Directives(string policy) => policy.Split(';', StringSplitOptions.TrimEntries);

    [GeneratedRegex("""<script(?![^>]*\ssrc=)(?![^>]*\stype="application/(?:ld\+)?json")[^>]*>(?<text>[\s\S]*?)</script>""")]
    private static partial Regex InlineScript();

    [GeneratedRegex("""<[a-zA-Z][^>]*\son[a-z]+\s*=""")]
    private static partial Regex EventHandler();

    [GeneratedRegex("""=\s*["']?\s*javascript:""", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptAddress();

    [GeneratedRegex("""const KATEX = '(?<folder>[^']+)';""")]
    private static partial Regex KatexFolder();
}

public class TurnstileContentSecurityPolicyTests(TurnstileHost host) : IClassFixture<TurnstileHost>
{
    [Fact]
    public async Task The_challenge_policy_has_the_hash_of_its_script_and_the_Turnstile_origin()
    {
        var cancellation = TestContext.Current.CancellationToken;

        using var response = await host.Client().GetAsync("/items?armorType=Plate", cancellation);

        var policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        var script = Assert.Single(ContentSecurityPolicyTests.InlineScripts(await response.Content.ReadAsStringAsync(cancellation)));
        var scripts = ContentSecurityPolicyTests.Directive(policy, "script-src");

        Assert.Contains(ContentSecurityPolicy.Hash(script), scripts);
        Assert.Contains(ContentSecurityPolicy.Turnstile, scripts);
        Assert.Contains(ContentSecurityPolicy.Turnstile, ContentSecurityPolicyTests.Directive(policy, "frame-src"));
        ContentSecurityPolicyTests.AssertDefinesNoFallbackDirectives(policy);
        ContentSecurityPolicyTests.AssertRunsNoPageText(policy);
    }
}
