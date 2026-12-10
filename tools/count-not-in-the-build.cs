// Counts the values the codex has no number for, in one export, and writes them as JSON.
//
//   dotnet run tools/count-not-in-the-build.cs -- <export folder> <json file> [page ...]
//       <export folder> is an output/export-<build>. With pages named ("/effect/1869", "/patch-notes"), those pages alone.
//
// The codex of this checkout runs in this process and answers every page its sitemap names, and the page of every entity
// in the export. A page that does not answer is under "failed". "pages" has the missing values each page prints. "texts"
// has each token of each text given to the codex's text renderer, and whether a value came with it, so a missing value
// counts whatever the codex prints for it. tools/check-not-in-the-build.cs runs this once for each side of its comparison.
#:package Microsoft.AspNetCore.Mvc.Testing@10.0.14
#:project ../src/Fellowship.Codex/Fellowship.Codex.csproj
#:property TargetFramework=net10.0
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true
#:property NuGetAudit=false

using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

using Fellowship.Codex;
using Fellowship.Codex.Models;
using Fellowship.Codex.Services;
using Fellowship.SDK;
using Fellowship.SDK.Documents;
using Fellowship.SDK.Models;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: count-not-in-the-build <export folder> <json file> [page ...]");
    return 2;
}

var export = Path.GetFullPath(args[0]);
var only = args.Skip(2).ToHashSet(StringComparer.OrdinalIgnoreCase);

string[] markers =
[
    .. new[]
    {
        CodexView.Constant(null),
        Substitution.Missing.Text,
        PlaceholderService.Unresolved(new Placeholder { FromOwnConstants = true }).Text,
    }.Distinct().Order(StringComparer.Ordinal),
];

var marked = new Regex(string.Join('|', markers.Where(marker => marker.Length > 0).OrderByDescending(marker => marker.Length).Select(Regex.Escape)));

Environment.SetEnvironmentVariable(FolderExportSource.Variable, export);
Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Production");
Environment.SetEnvironmentVariable("ASPNETCORE_TEST_CONTENTROOT_FELLOWSHIP_CODEX", Codex());
Environment.SetEnvironmentVariable("Logging__LogLevel__Default", "None");

await using var host = new WebApplicationFactory<SitemapUrl>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
{
    var renderer = services.Single(service => service.ServiceType == typeof(IRichTextService));

    if (renderer.ImplementationFactory is not { } make) throw new InvalidOperationException("IRichTextService has no factory to record.");

    services.Remove(renderer);
    services.AddSingleton(provider => RecordedText.Of((IRichTextService)make(provider), markers));
}));

using var client = host.CreateClient();

var store = host.Services.GetRequiredService<IEntityStoreService>();
var view = host.Services.GetRequiredService<ICodexViewService>();
var placeholders = host.Services.GetRequiredService<IPlaceholderService>();
var newest = ExportFolders.Id(Path.GetFileName(export));

var sitemap = Sitemap.Urls(host.Services)
    .Select(url => url.Path)
    .Where(path => path != $"/patch-notes/{newest}")
    .Concat(only)
    .ToHashSet(StringComparer.Ordinal);

var addresses = sitemap
    .Concat(store.Entities
        .Where(document => store.All(EntityTypes.TypeOf(document), document.Id).Count > 1 && PublicTypes.IsSearched(document))
        .Select(document => view.Href(document, store.Wearer(document)?.Name)))
    .Concat(store.Entities.Select(Address).Except(sitemap.Select(Page), StringComparer.Ordinal))
    .Distinct(StringComparer.Ordinal)
    .Where(path => only.Count == 0 || only.Contains(Page(path)))
    .ToArray();

var shared = addresses.GroupBy(Page, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);

var pages = new ConcurrentDictionary<string, string[]>(StringComparer.Ordinal);
var readings = new ConcurrentDictionary<string, string[]>(StringComparer.Ordinal);
var failed = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);

await Parallel.ForEachAsync(addresses, new ParallelOptions { MaxDegreeOfParallelism = 16 }, async (address, cancellation) =>
{
    string html;

    try
    {
        if (await Html(address, cancellation) is not { } answered) return;

        html = answered;
    }
    catch (Exception failure) when (failure is not OperationCanceledException)
    {
        failed[address] = $"{failure.GetBaseException().GetType().Name}: {failure.GetBaseException().Message}";
        return;
    }

    var lines = Marked(html);

    if (shared.Contains(Page(address))) readings[address] = lines;

    pages.AddOrUpdate(Page(address), lines, (_, others) => others.Length >= lines.Length ? others : lines);
});

var tokens = new SortedDictionary<string, bool>(StringComparer.Ordinal);

foreach (var document in store.Entities)
{
    var page = Address(document);

    if (only.Count > 0 && !only.Contains(page)) continue;

    var read = document is RadianceDocument radiance
        ? CodexView.PlaceholdersOf(document).Concat(radiance.OverflowPlaceholders ?? [])
        : CodexView.PlaceholdersOf(document);

    foreach (var placeholder in read)
    {
        var token = $"{page} {{{placeholder.Key}}}";
        var reading = placeholders.Reading(placeholder, new TooltipQuery(), null);
        var resolved = reading.Resolved && !markers.Contains(reading.Text);

        tokens[token] = resolved && tokens.GetValueOrDefault(token, true);
    }
}

await using (var file = File.Create(args[1]))
{
    await JsonSerializer.SerializeAsync(file, new
    {
        build = newest,
        markers,
        pages = new SortedDictionary<string, string[]>(pages, StringComparer.Ordinal),
        readings = new SortedDictionary<string, string[]>(readings, StringComparer.Ordinal),
        tokens,
        texts = new SortedDictionary<string, bool>(RecordedText.Tokens, StringComparer.Ordinal),
        entities = store.Entities.Select(Address).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal),
        failed = new SortedDictionary<string, string>(failed, StringComparer.Ordinal),
    });
}

Console.WriteLine($"{newest}: {pages.Values.Sum(lines => lines.Length)} on {pages.Count(page => page.Value.Length > 0)} of {pages.Count} pages, {RecordedText.Tokens.Count(token => !token.Value)} of {RecordedText.Tokens.Count} tokens, {failed.Count} failed.");

return 0;

// An entity the sitemap leaves out has no page when its address answers 404.
async Task<string?> Html(string address, CancellationToken cancellation)
{
    for (var attempt = 0; ; attempt++)
    {
        using var response = await client.GetAsync(address, cancellation);

        if (response.IsSuccessStatusCode) return await response.Content.ReadAsStringAsync(cancellation);

        if (response.StatusCode == HttpStatusCode.NotFound && !sitemap.Contains(address)) return null;

        if (response.StatusCode != HttpStatusCode.ServiceUnavailable || attempt == 20)
        {
            throw new InvalidOperationException($"HTTP {(int)response.StatusCode}");
        }

        await Task.Delay(500, cancellation);
    }
}

string[] Marked(string html)
{
    var body = html[Math.Max(0, html.IndexOf("<body", StringComparison.OrdinalIgnoreCase))..];
    var text = Regex.Replace(body, @"<(script|style)\b.*?</\1>", "\n", RegexOptions.Singleline | RegexOptions.IgnoreCase);

    text = Regex.Replace(text, @"</?(span|b|i|em|strong|a|ins|del|code|small|sup|sub)\b[^>]*>", string.Empty, RegexOptions.IgnoreCase);
    text = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]*>", "\n"));

    return
    [
        .. text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(line => Enumerable.Repeat(line, marked.Count(line))),
    ];
}

static string Address(EntityDocument document) => $"/{EntityTypes.Slug(EntityTypes.TypeOf(document))}/{document.Id}";

static string Page(string address)
{
    var parts = address.Split('?')[0].Split('/', StringSplitOptions.RemoveEmptyEntries);

    return parts is [var slug, var id, _] && int.TryParse(id, out _) ? $"/{slug}/{id}" : "/" + string.Join('/', parts);
}

static string Codex([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
    Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "src", "Fellowship.Codex"));

// The codex's text renderer, with a record of the value each call gives each token.
public class RecordedText : DispatchProxy
{
    private IRichTextService renderer = null!;

    private string[] markers = [];

    // "<text> {token}", and whether every call gives that token a value.
    public static ConcurrentDictionary<string, bool> Tokens { get; } = new(StringComparer.Ordinal);

    public static IRichTextService Of(IRichTextService renderer, string[] markers)
    {
        var recorded = Create<IRichTextService, RecordedText>();

        ((RecordedText)(object)recorded).renderer = renderer;
        ((RecordedText)(object)recorded).markers = markers;

        return recorded;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? given)
    {
        if (given is [string text, var second, ..] && second is null or IReadOnlyDictionary<string, Substitution>)
        {
            var values = second as IReadOnlyDictionary<string, Substitution>;

            foreach (Match token in Regex.Matches(text, @"\{([^{}<>]*)\}"))
            {
                var valued = values is not null && values.TryGetValue(token.Groups[1].Value, out var value) &&
                    value.Resolved && !string.IsNullOrWhiteSpace(value.Text) && !markers.Contains(value.Text);

                Tokens.AddOrUpdate($"{Regex.Replace(text, @"\s+", " ")} {token.Value}", valued, (_, others) => others && valued);
            }
        }

        try
        {
            return method!.Invoke(renderer, given);
        }
        catch (TargetInvocationException failure) when (failure.InnerException is { } inner)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(inner);
            throw;
        }
    }
}
