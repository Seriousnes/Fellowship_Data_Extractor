using System.Net;
using System.Net.Http.Json;

using Microsoft.Extensions.DependencyInjection;

using Fellowship.Codex.Endpoints;

namespace Fellowship.Codex.Tests;

[Collection(Admin.Name)]
public sealed class RemovedPageTests(AdminHost host)
{
    private IExportHistoryService History => host.Factory.Services.GetRequiredService<IExportHistoryService>();

    private IPatchNotesService Notes => host.Factory.Services.GetRequiredService<IPatchNotesService>();

    private ICodexViewService Ui => host.Factory.Services.GetRequiredService<ICodexViewService>();

    [Fact]
    public async Task Each_removed_entity_page_has_its_removal_alert()
    {
        var cancellation = TestContext.Current.CancellationToken;

        Assert.NotEmpty(History.Removals);

        foreach (var removal in History.Removals)
        {
            var reading = removal.Readings[0];

            var response = await host.Client().GetAsync(Ui.Path(reading), cancellation);
            var body = await response.Content.ReadAsStringAsync(cancellation);

            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{Ui.Path(reading)} answered {response.StatusCode}");
            Assert.Contains($"Removed in build {WebUtility.HtmlEncode(Notes.Label(removal.RemovedIn))}", body);
        }
    }

    [Fact]
    public async Task Each_removed_entity_has_a_tooltip_from_the_newest_build_holding_it()
    {
        var cancellation = TestContext.Current.CancellationToken;

        foreach (var removal in History.Removals)
        {
            var reading = removal.Readings[0];
            var address = ExportTooltipEndpoint.Address(removal.Build, EntityTypes.TypeOf(reading), reading.Id);

            using var request = new HttpRequestMessage(new HttpMethod("QUERY"), address)
            {
                Content = JsonContent.Create(new { }),
            };

            var response = await host.Client().SendAsync(request, cancellation);

            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{address} answered {response.StatusCode}");
        }
    }
}
