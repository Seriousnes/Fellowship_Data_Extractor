namespace Fellowship.Codex.Services;

public static class CodexServices
{
    public static IServiceCollection AddCodexServices(this IServiceCollection services)
    {
        services.AddSingleton<ExportHistoryHolder>();

        services.AddSingleton(s =>
        {
            var snapshot = s.GetRequiredService<ExportHistoryHolder>().History.Snapshot;

            return new FellowshipExport(snapshot.Settings, snapshot.Entities);
        });

        services.AddSingleton<IEntityStoreService>(s => new EntityStoreService(
            s.GetRequiredService<FellowshipExport>(),
            s.GetRequiredService<ILogger<EntityStoreService>>()));
        services.AddSingleton<IExportHistoryService>(s =>
            new ExportHistoryService(s.GetRequiredService<ExportHistoryHolder>().History));
        services.AddSingleton(_ => BuildVersions.Load());
        services.AddSingleton<IPatchNotesService>(s => new PatchNotesService(
            s.GetRequiredService<ExportHistoryHolder>().History,
            s.GetRequiredService<IExportHistoryService>(),
            s.GetRequiredService<ICodexViewService>(),
            s.GetRequiredService<BuildVersions>()));
        services.AddSingleton<IDesignTokenService>(s =>
            new DesignTokenService(s.GetRequiredService<IEntityStoreService>().Settings));
        services.AddSingleton<IRichTextService>(s =>
            new RichTextService(s.GetRequiredService<IEntityStoreService>().Settings.TextStyles));

        services.AddSingleton<IChromeAssetService, ChromeAssetService>();
        services.AddSingleton<IPlaceholderService, PlaceholderService>();

        services.AddSingleton<ICodexService, CodexService>();
        services.AddSingleton<IMenuService, MenuService>();
        services.AddSingleton<ISearchIndexService, SearchIndexService>();
        services.AddSingleton<ICodexSearchService, CodexSearchService>();
        services.AddSingleton<ICodexViewService, CodexViewService>();
        services.AddSingleton<ISuggestionService, SuggestionService>();

        return services;
    }

    public static IServiceCollection AddTooltipServices(this IServiceCollection services)
    {
        services.AddSingleton<ITooltipViewService, TooltipViewService>();
        services.AddSingleton<IFragmentService, FragmentService>();
        services.AddSingleton<ITooltipService, TooltipService>();

        return services;
    }

    public static IServiceCollection AddCardServices(this IServiceCollection services)
    {
        services.AddSingleton<Embeds.CardMarkup>();
        services.AddSingleton<Embeds.TooltipProse>();
        services.AddSingleton<Embeds.CardRenderer>();

        foreach (var card in typeof(Embeds.IEntityCard).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(Embeds.IEntityCard))))
        {
            services.AddSingleton(typeof(Embeds.IEntityCard), card);
        }

        services.AddSingleton<ICardService, CardService>();

        return services;
    }

    public static async Task LoadExportAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        services.GetRequiredService<ExportHistoryHolder>().History =
            await services.GetRequiredService<IExportSource>().LoadAsync(cancellationToken);
    }
}
