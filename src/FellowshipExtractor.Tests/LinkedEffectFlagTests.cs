using System.Text.Json.Nodes;

namespace FellowshipExtractor.Tests;

/// <summary>A link's removal and stack flags are the component's, or the constructor's where the asset leaves them out.</summary>
public sealed class LinkedEffectFlagTests
{
    private const int DamageTakenReduction = 2291;
    private const int SelfBuff = 1486;

    private static JsonObject Effect(int id) =>
        Export.Loaded.Documents.Single(document => document.Type == EntityType.Effect && document.Id == id).Body;

    [Fact]
    public void ALinkStatingNoFlagHasTheConstructorsFlags()
    {
        var link = Assert.Single(Effect(DamageTakenReduction)["linkedBy"]!.AsArray())!;
        var flags = link["flags"]!;

        Assert.Equal(SelfBuff, link["parent"]!["id"]!.GetValue<int>());
        Assert.True(flags["shouldChildrenRemoveLinkedOnDestroy"]!.GetValue<bool>());
        Assert.True(flags["shouldParentRemoveLinkedOnDestroy"]!.GetValue<bool>());
        Assert.False(flags["shouldChildrenUpdateLinkedStackCount"]!.GetValue<bool>());
        Assert.False(flags["shouldParentUpdateLinkedStackCount"]!.GetValue<bool>());
    }

    [Fact]
    public void EveryLinkHasItsFlags() =>
        Assert.All(
            Export.Loaded.Documents
                .Where(document => document.Type == EntityType.Effect)
                .SelectMany(document => document.Body["linkedBy"]?.AsArray() ?? []),
            link => Assert.NotNull(link!["flags"]));
}
