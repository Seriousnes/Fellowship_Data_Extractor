using System.Net;

using Microsoft.Extensions.DependencyInjection;

namespace Fellowship.Codex.Tests;

[Collection(Admin.Name)]
public sealed class BuildLabelTests(AdminHost host)
{
    private IPatchNotesService Notes => host.Factory.Services.GetRequiredService<IPatchNotesService>();

    private IExportHistoryService History => host.Factory.Services.GetRequiredService<IExportHistoryService>();

    private BuildVersions Versions => host.Factory.Services.GetRequiredService<BuildVersions>();

    [Fact]
    public void The_current_build_label_is_its_project_version_then_its_build_id()
    {
        var version = Versions.Of(History.Builds[0]);

        Assert.False(string.IsNullOrEmpty(version));
        Assert.Equal($"{version} ({History.Builds[0]})", Notes.Label(History.Builds[0]));
    }

    [Fact]
    public void A_build_with_no_project_version_is_labelled_by_its_build_id() =>
        Assert.Equal("1000", Notes.Label("1000"));

    [Fact]
    public void Each_listed_build_version_names_an_exported_build_and_labels_it()
    {
        var versions = Versions.All;

        Assert.NotEmpty(versions);

        foreach (var version in versions)
        {
            Assert.Contains(version.Build, History.Builds);
            Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", version.ProjectVersion);
            Assert.Equal($"{version.ProjectVersion} ({version.Build})", Notes.Label(version.Build));
        }
    }

    [Fact]
    public async Task The_patch_notes_page_heads_the_build_with_its_label()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var newest = Notes.Builds[0];

        var response = await host.Client().GetAsync(Fellowship.Codex.Components.Pages.PatchNotes.Address(newest), cancellation);
        var body = await response.Content.ReadAsStringAsync(cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($">Build {WebUtility.HtmlEncode(Notes.Label(newest))}</h1>", body);
    }
}
