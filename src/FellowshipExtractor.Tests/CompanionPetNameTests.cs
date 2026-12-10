using CUE4Parse.UE4.Assets.Exports;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Tests;

public sealed class CompanionPetNameTests
{
    private const string PetClass = "CRCompanionPetAsset";
    private const string PetIdField = "PetID";
    private const string PetNameField = "PetName";
    private const string ItemTable = "ItemID";
    private const string SnowmanPet = "ItemID.CompanionPet.Snowman.Base";

    private static readonly Lazy<IReadOnlyDictionary<string, UObject>> Pets = new(() =>
        AssetRegistry.ReadAssets(Export.Provider)
            .Where(asset => asset.AssetClass.Text == PetClass)
            .Select(asset => Export.Provider.LoadPackageObject<UObject>(AbilityPresentationIndex.PackagePath(asset.ObjectPath)))
            .Where(pet => PropertyWalk.GetString(pet, PetIdField) is not null)
            .ToDictionary(pet => PropertyWalk.GetString(pet, PetIdField)!, StringComparer.OrdinalIgnoreCase));

    private static readonly Lazy<IReadOnlyDictionary<int, string>> Tags = new(() =>
        CsvTables.Current([.. CsvTables.ReadTags(Export.Provider)])
            .Where(tag => tag.Table == ItemTable)
            .ToDictionary(tag => tag.NetId, tag => tag.Name));

    private static IEnumerable<(int Id, string? Name)> Documents =>
        Export.Loaded.Documents
            .Where(document => document.Type == EntityType.CompanionPet)
            .Select(document => (document.Id, document.Name));

    [Fact]
    public void TheSnowmanPetsNameEndsInAnAbbreviationAndItsDocumentHasIt()
    {
        var name = PropertyWalk.GetString(Pets.Value[SnowmanPet], PetNameField);

        Assert.Equal("Thistlefrost Jr.", name);
        Assert.Equal(name, DocumentProjection.Name(new Entity { DisplayName = name }));
        Assert.Equal(name, Documents.Single(document => Tags.Value[document.Id] == SnowmanPet).Name);
    }

    [Fact]
    public void ACompanionPetDocumentHasTheNameOfItsAssetAndNoNameWithoutOne()
    {
        Assert.NotEmpty(Documents);

        foreach (var (id, name) in Documents)
        {
            var named = Pets.Value.TryGetValue(Tags.Value[id], out var pet)
                ? PropertyWalk.GetString(pet, PetNameField)
                : null;

            Assert.Equal(named, name);
        }
    }

    [Theory]
    [InlineData("ItemID.CompanionPet.Orc.Base")]
    [InlineData("UB_CadavrianBannerman.WarHorn")]
    [InlineData(".WarHorn")]
    [InlineData("Legendary_Wrists_A CriticalStrike")]
    public void ANameWithAFullStopOrAnUnderscoreJoiningTwoPartsIsABuildLabel(string label) =>
        Assert.Null(DocumentProjection.Name(new Entity { DisplayName = label }));

    [Theory]
    [InlineData("Damage done increased by 30%.")]
    [InlineData("Reconnecting...")]
    public void ANameWithAFullStopAfterASymbolOrBeforeAnotherFullStopProjectsNoName(string label) =>
        Assert.Null(DocumentProjection.Name(new Entity { DisplayName = label }));

    [Theory]
    [InlineData("Thistlefrost Jr.")]
    [InlineData("Dr. Bones")]
    public void ANameWithAFullStopEndingAWordIsKept(string name) =>
        Assert.Equal(name, DocumentProjection.Name(new Entity { DisplayName = name }));
}
