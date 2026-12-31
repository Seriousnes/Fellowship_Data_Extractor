using System.Text.Json.Nodes;

namespace FellowshipExtractor.Tests;

public sealed class TalentSlotTests
{
    private const int Hemotoxin = 205;
    private const int GushingBlood = 122;

    private static IEnumerable<(int Id, JsonObject Body)> Of(EntityType type) =>
        Export.Loaded.Documents
            .Where(document => document.Type == type)
            .Select(document => (document.Id, document.Body));

    [Theory]
    [InlineData(Hemotoxin, 14)]
    [InlineData(GushingBlood, 16)]
    public void A_talent_has_the_number_of_its_slot(int id, int slot)
    {
        var (_, talent) = Assert.Single(Of(EntityType.Talent), talent => talent.Id == id);

        Assert.Equal(slot, (int)talent["slot"]!);
    }

    [Fact]
    public void Each_talent_slot_holds_the_talent_naming_its_id()
    {
        var talents = Of(EntityType.Talent).ToDictionary(talent => talent.Id, talent => (int?)talent.Body["slot"]);
        var slots = Of(EntityType.TalentSlot).ToArray();

        Assert.NotEmpty(slots);
        Assert.All(slots, slot => Assert.Equal(slot.Id, talents[(int)slot.Body["talent"]!["id"]!]));
    }
}
