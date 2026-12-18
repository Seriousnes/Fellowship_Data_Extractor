using System.Text.Json.Nodes;

namespace FellowshipExtractor.Tests;

/// <summary>
/// An effect with no name of its own has the name of the one named main effect naming it in an actor dependency
/// component. An unread effect has the name of the one named entity with a Blueprint holding it in a variable no graph
/// reads.
/// </summary>
public sealed class BorrowedEffectNameTests
{
    private static JsonObject Effect(int id) =>
        Export.Loaded.Documents.Single(document => document.Type == EntityType.Effect && document.Id == id).Body;

    [Theory]
    [InlineData(2433, "Vanguard's Advance", "effect", 2429)]
    [InlineData(3088, "Aftershock", "effect", 2428)]
    [InlineData(2339, "Unscarred Soul", "ability", 1591)]
    public void AnEffectWithNoNameOfItsOwnBorrowsTheNameOfItsOneSource(int id, string name, string type, int source)
    {
        var effect = Effect(id);

        Assert.Equal(name, effect["name"]!.GetValue<string>());
        Assert.Equal(type, effect["nameBorrowedFrom"]!["type"]!.GetValue<string>());
        Assert.Equal(source, effect["nameBorrowedFrom"]!["id"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(2429, "effectAppliedToTheInstigatorOfTheMainEffect", 2433, "Vanguard's Advance")]
    [InlineData(2428, "effectAppliedToTheOwnerOfTheMainEffect", 3088, "Aftershock")]
    public void TheMainEffectNamesItsDependentEffect(int id, string field, int dependent, string name)
    {
        var reference = Effect(id)[field]!;

        Assert.Equal(dependent, reference["id"]!.GetValue<int>());
        Assert.Equal(name, reference["name"]!.GetValue<string>());
    }
}
