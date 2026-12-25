namespace Fellowship.Codex.Tests;

[Collection(Corpus.Name)]
public sealed class ArmorTypeTests(Export export)
{
    private const string WeaponSlot = "Weapon";

    private IEnumerable<ItemDocument> Items(string slot) =>
        export.Store.Entities.OfType<ItemDocument>().Where(item => item.Slot == slot);

    private static bool Helenas(ItemDocument weapon) => weapon.Hero == Hero.Helena && weapon.RuleSet is not null;

    [Theory]
    [InlineData("Neck")]
    [InlineData("Ring")]
    public void An_unarmored_slot_has_no_armor_type(string slot)
    {
        Assert.NotEmpty(Items(slot));
        Assert.All(Items(slot), item => Assert.Null(item.ArmorType));
    }

    [Fact]
    public void A_weapon_of_another_hero_has_no_armor()
    {
        var weapons = Items(WeaponSlot).Where(weapon => !Helenas(weapon)).ToArray();

        Assert.NotEmpty(weapons);
        Assert.All(weapons, weapon => Assert.Null(weapon.ArmorType));
        Assert.All(weapons, weapon =>
            Assert.Null(StatMagnitudes.Armor(weapon, export.Store.Settings.StatCalculation, 300)));
    }

    [Theory]
    [InlineData(315, 303)]
    [InlineData(255, 256)]
    [InlineData(240, 245)]
    public void Helenas_weapons_have_the_armor_the_combat_log_has(int itemLevel, int armor)
    {
        var weapons = Items(WeaponSlot).Where(Helenas).ToArray();

        Assert.NotEmpty(weapons);
        Assert.All(weapons, weapon =>
            Assert.Equal(armor, StatMagnitudes.Armor(weapon, export.Store.Settings.StatCalculation, itemLevel)));
    }
}
