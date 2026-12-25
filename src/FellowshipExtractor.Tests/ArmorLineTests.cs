using System.Text.Json;

using Fellowship.Codex.Models;

using Fellowship.SDK.Documents;

namespace FellowshipExtractor.Tests;

public sealed class ArmorLineTests
{
    private const int SahrilsArms = 5981;
    private const int RubelliteRing = 5930;
    private const string Helena = "Helena";

    private static readonly JsonSerializerOptions Reading = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private static ItemDocument Item(int id, string hero)
    {
        var body = Export.Loaded.Documents
            .Where(document => document.Type == EntityType.Item && document.Id == id)
            .Select(document => document.Body)
            .FirstOrDefault(body => body["heroes"]!.AsArray().Any(name => name!.GetValue<string>() == hero))
            ?? throw new InvalidOperationException($"Item {id} of {hero} is not in the export.");

        return new ItemDocument
        {
            Id = id,
            Slot = body["slot"]?.GetValue<string>(),
            ArmorType = body["armorType"]?.GetValue<string>() is { } armor
                ? Enum.Parse<Fellowship.SDK.ArmorType>(armor)
                : null,
            Stats = body["stats"].Deserialize<IReadOnlyList<StatSlot>>(Reading),
        };
    }

    private static decimal? Armor(int id, int itemLevel, string hero = Helena) =>
        StatMagnitudes.Armor(Item(id, hero), Export.Loaded.Settings.StatCalculation, itemLevel);

    [Fact]
    public void ASlotThatWearsNoArmorHasNone() =>
        Assert.Null(Armor(RubelliteRing, 360));

    [Fact]
    public void RisesWithItemLevel() =>
        Assert.True(Armor(SahrilsArms, 360) > Armor(SahrilsArms, 315));

    [Theory]
    [InlineData("Meiko")]
    [InlineData("Xavian")]
    public void AWeaponOfAnotherTankHasNone(string hero) =>
        Assert.Null(Armor(SahrilsArms, 315, hero));
}
