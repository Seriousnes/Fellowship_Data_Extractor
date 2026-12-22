using Fellowship.Codex;
using Fellowship.Codex.Components;
using Fellowship.Codex.Endpoints;
using Fellowship.Codex.Services;
using Fellowship.Codex.Usage;
using Fellowship.Storage;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddOpenApi(ApiDocument.Name, options =>
{
    options.AddDocumentTransformer<ApiInfo>();
    options.AddDocumentTransformer<QueryOperations>();
    options.AddOperationTransformer<StatsNote>();
    options.AddOperationTransformer<ListParameters>();
    options.AddOperationTransformer<BrowsingParameters>();
    options.AddOperationTransformer<RecordListParameters>();
    options.AddSchemaTransformer<TypeSlugs>();
    options.AddSchemaTransformer<ParameterNumbers>();
});
builder.Services.AddProblemDetails();
builder.Services.AddValidation();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.DefaultIgnoreCondition =
        System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;

    options.SerializerOptions.Converters.Add(
        new System.Text.Json.Serialization.JsonStringEnumConverter());
});

FolderExportSource? folder = null;

if (StorageExtensions.Configured(builder.Configuration))
{
    builder.AddStorage();
    builder.Services.AddSingleton<IExportSource, StorageExportSource>();
    builder.Services.AddSingleton<ITextureSource, StorageTextureSource>();
    builder.Services.AddHttpClient();
    builder.Services.AddSingleton<ITextureReader, StorageTextureReader>();
}
else
{
    folder = new FolderExportSource(FolderExportSource.Located());
    builder.Services.AddSingleton<IExportSource>(folder);
    builder.Services.AddSingleton<ITextureSource, FolderTextureSource>();
    builder.Services.AddSingleton<ITextureReader>(new FolderTextureReader(folder.Root));
}

builder.Services.AddCodexServices();
builder.Services.AddTooltipServices();
builder.Services.AddCardServices();

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddResponseCompression(options => options.EnableForHttps = true);
builder.Services.AddServing();

// Siteverify tokens are single-use, so the client has no retries, and a 10 s timeout fails closed.
builder.Services.AddSingleton(TurnstileSettings.From(builder.Configuration, builder.Environment));
#pragma warning disable EXTEXP0001 // RemoveAllResilienceHandlers removes the default handler from one client.
builder.Services
    .AddHttpClient<TurnstileVerification>(TurnstileVerification.ClientName, http => http.Timeout = TurnstileVerification.Timeout)
    .RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001

var usage = builder.AddUsage();

var app = builder.Build();

await app.Services.LoadExportAsync(app.Lifetime.ApplicationStopping);

if (await Sitemap.WriteIfRequestedAsync(app)) return;

app.UseUsage(usage);
app.UseMiddleware<ContentSecurityPolicy>();
app.UseMiddleware<CatalogueFilterGate>();
app.UseMiddleware<CrawlerValidators>();

app.MapDefaultEndpoints();
app.MapOpenApi();

app.UseCors();
app.UseOutputCache();
app.UseResponseCompression();
app.UseTimedRateLimiter();
app.UseRequestTimeouts();
app.MapStaticAssets();

if (folder is not null) app.UseStaticFiles(Textures.From(folder.Root));

app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint(ApiDocument.Route, ApiDocument.Title);
    options.RoutePrefix = ApiDocument.Ui;
    options.DocumentTitle = ApiDocument.Title;
});

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// ContentSecurityPolicy sets frame-ancestors with every other directive, so Blazor's own header is off.
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode(options => options.ContentSecurityFrameAncestorsPolicy = null)
    .ServePages();

CatalogueFilterGate.MapPass(app);
app.MapCards();
app.MapEmbeddedTooltips();
app.MapAdmin(usage);

app.MapGroup(string.Empty).Serve().RequireCors(Serving.Origins).MapApiEndpoints();

app.Run();
