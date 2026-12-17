using System.Globalization;
using System.Text.RegularExpressions;
using Fellowship.SDK.Documents;

namespace FellowshipExtractor.Tests;

public sealed partial class GlyphConstantsTests
{
    private const int TheMonarch = 705;

    private const string AccelerationToken = "CooldownAcceleration";
    private const string MonarchRows ="Finesse.MajorIncreasedCooldownRecoveryPerHaste.";
    private const string CooldownAcceleration = MonarchRows + "CooldownAcceleration";
    private const string HasteThreshold = MonarchRows + "HasteThreshold";
    private const string BonusIncreasePerHaste = MonarchRows + "BonusIncreasePerHasteInPercentage";

    private static IReadOnlyList<GlyphDocument> Glyphs =>
        [.. EntityStoreCorpusTests.Store.Entities.OfType<GlyphDocument>()];

    private static GlyphDocument Monarch => Glyphs.Single(glyph => glyph.Id == TheMonarch);

    [GeneratedRegex(@"up to a maximum of (\d+(?:\.\d+)?)%")]
    private static partial Regex PrintedMaximum { get; }

    [Fact]
    public void EveryGlyphConstantHasAValueAtEachRank()
    {
        Assert.NotEmpty(Glyphs);

        foreach (var glyph in Glyphs)
        {
            Assert.NotEmpty(glyph.Constants!);
            Assert.All(glyph.Constants!.Values, ranks => Assert.Equal(glyph.MaxRank, ranks.Count));
        }
    }

    [Theory]
    [InlineData(CooldownAcceleration)]
    [InlineData(HasteThreshold)]
    [InlineData(BonusIncreasePerHaste)]
    public void TheMonarchStatesEachRowOfItsFormula(string row) => Assert.Contains(row, Monarch.Constants!.Keys);

    [Fact]
    public void TheMonarchsCooldownAccelerationMatchesItsPrintedRanks()
    {
        Assert.Contains($"{{{AccelerationToken}}}", Monarch.Description!);

        var printed = Assert.Single(Monarch.Placeholders!, placeholder => placeholder.Key == AccelerationToken);

        Assert.True(printed.Percent);
        Assert.Equal(Monarch.Constants![CooldownAcceleration], printed.Ranks!.Select(rank => (double?)rank));
    }

    [Fact]
    public void TheMonarchsHasteTermReachesItsPrintedMaximum()
    {
        var printed = PrintedMaximum.Match(Monarch.Description!);
        Assert.True(printed.Success);

        var thresholds = Monarch.Constants![HasteThreshold];
        var bonuses = Monarch.Constants![BonusIncreasePerHaste];

        for (var rank = 0; rank < thresholds.Count; rank++)
        {
            Assert.Equal(Percent(printed.Groups[1].Value), thresholds[rank]!.Value * bonuses[rank]!.Value * 100, 9);
        }
    }

    private static double Percent(string printed) => double.Parse(printed, CultureInfo.InvariantCulture);
}
