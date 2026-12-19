using Fellowship.SDK;

using FellowshipExtractor.Output;
using FellowshipExtractor.Textures;

using SkiaSharp;

namespace FellowshipExtractor.Tests;

public sealed class ExportedChromeTests
{
    private const string NumeralFamily = "T_Borders_ItemRomanNumerals_";

    private static readonly string[] Tinted =
    [
        "T_Borders_Frame_TooltipRarityFrame",
        "T_Backgrounds_TooltipHeader_Rarity",
        "T_Borders_RarityFrame",
        "T_Borders_RarityGlow",
    ];

    private static readonly string[] SlotStack =
    [
        "T_Borders_EmptyWithoutFrame",
        "T_Borders_Glows_ItemSquare",
        "T_Borders_RarityFrame",
        "T_Borders_RarityGlow",
        "T_Borders_GlassFrame",
        "T_Borders_SlotHoverHighlight",
    ];

    private static readonly string[] Numerals = ["I", "II", "III", "IV", "V", "VI", "VII", "VIII"];

    private static readonly string[] SlotPlates = ["T_Borders_EmptySlot", "T_Icons_Gems_EmptySlot"];

    private static readonly (string Texture, string Row)[] ModifierChrome =
    [
        ("T_Icons_Generic_WeaponSkill", "core.primary-200"),
        ("T_Icons_Generic_TooltipSlot", "core.primary-main"),
        ("T_Icons_Generic_Gem", "core.primary-200"),
        ("T_Backgrounds_TooltipSlot_Gradient_Decor", "core.secondary-600"),
    ];

    private static string Ui(string name) =>
        Path.Combine(Export.Loaded.Ui, TextureSizes.File(name, TextureSize.Full));

    private static IReadOnlyList<RarityEntry> Ladder => Export.Loaded.Settings.Rarities;

    private static SKColor Colour(string rarity) =>
        SKColor.Parse(Export.Loaded.Settings.Colors[Export.Loaded.Settings.RarityColorRows[rarity]]);

    [Fact]
    public void TheGoldRuleIsWrittenAsFourRowsAndEveryOneOfThemIsPainted()
    {
        var file = Ui(GoldBand.Texture);
        Assert.True(File.Exists(file), $"{GoldBand.Texture} was not written.");

        using var band = PixelImage.Load(File.ReadAllBytes(file));

        Assert.Equal(GoldBand.Height, band.Height);

        var blank = new List<string>();

        for (var y = 0; y < band.Height; y++)
        {
            var painted = false;
            for (var x = 0; x < band.Width && !painted; x++) painted = band.GetPixel(x, y).Alpha > 0;

            if (!painted) blank.Add($"row {y} of the band is empty");
        }

        Assert.Empty(blank);
    }

    [Fact]
    public void TheGoldRuleIsCroppedFromRowsTwentyFourToTwentySevenOfAFiftySixRowCanvas()
    {
        using var canvas = new SKBitmap(PixelImage.Info(2, GoldBand.CanvasHeight));

        for (var y = 0; y < canvas.Height; y++)
        {
            for (var x = 0; x < canvas.Width; x++) canvas.SetPixel(x, y, new SKColor((byte)y, 0, 0, byte.MaxValue));
        }

        using var band = PixelImage.Load(GoldBand.Crop(canvas));

        Assert.Equal(GoldBand.Height, band.Height);
        Assert.Equal(
            [GoldBand.FirstRow, GoldBand.FirstRow + 1, GoldBand.FirstRow + 2, GoldBand.LastRow],
            [.. Enumerable.Range(0, band.Height).Select(y => (int)band.GetPixel(0, y).Red)]);

        using var shorter = new SKBitmap(PixelImage.Info(2, GoldBand.CanvasHeight - 1));

        var refused = Assert.Throws<InvalidOperationException>(() => GoldBand.Crop(shorter));
        Assert.Contains(GoldBand.Texture, refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EachOfTheFourTintedTexturesIsWrittenOncePerRarityBesideItsUntintedSelf()
    {
        var missing = new List<string>();

        foreach (var texture in Tinted)
        {
            if (!File.Exists(Ui(texture))) missing.Add(texture);

            foreach (var rung in Ladder)
            {
                var variant = TextureSizes.Variant(texture, rung.Name);
                if (!File.Exists(Ui(variant))) missing.Add(variant);
            }
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void EveryTintedVariantIsItsTextureMultipliedByTheRarityColourWithTheAlphaUntouched()
    {
        var wrong = new List<string>();

        foreach (var texture in Tinted)
        {
            using var source = PixelImage.Load(File.ReadAllBytes(Ui(texture)));

            foreach (var rung in Ladder)
            {
                var variant = TextureSizes.Variant(texture, rung.Name);
                using var tinted = PixelImage.Load(File.ReadAllBytes(Ui(variant)));

                if (Mismatch(source, tinted, Colour(rung.Name)) is { } reading) wrong.Add($"{variant} {reading}");
            }
        }

        Assert.Empty(wrong);
    }

    [Fact]
    public void EveryTextureTheSlotStackPaintsIsWritten()
    {
        string[] stack = [.. SlotStack, .. Numerals.Select(numeral => NumeralFamily + numeral)];
        string[] missing = [.. stack.Where(texture => !File.Exists(Ui(texture)))];

        Assert.Empty(missing);
    }

    [Fact]
    public void TheEmptySlotPlateAndTheEmptyGemSocketAreWritten()
    {
        string[] missing = [.. SlotPlates.Where(texture => !File.Exists(Ui(texture)))];

        Assert.Empty(missing);
    }

    [Fact]
    public void EveryTextureAModifierRowDrawsIsWrittenPlainAndMultipliedByTheColourRowItNames()
    {
        var wrong = new List<string>();

        foreach (var (texture, row) in ModifierChrome)
        {
            var plain = Ui(texture);

            if (!File.Exists(plain))
            {
                wrong.Add($"{texture} was not written");
                continue;
            }

            var variant = TextureSizes.Variant(texture, row.Replace('.', '-'));

            if (!File.Exists(Ui(variant)))
            {
                wrong.Add($"{variant} was not written");
                continue;
            }

            using var source = PixelImage.Load(File.ReadAllBytes(plain));
            using var painted = PixelImage.Load(File.ReadAllBytes(Ui(variant)));

            var colour = SKColor.Parse(Export.Loaded.Settings.Colors[row]);

            if (Mismatch(source, painted, colour) is { } reading) wrong.Add($"{variant} {reading}");
        }

        Assert.Empty(wrong);
    }

    private static string? Mismatch(SKBitmap source, SKBitmap tinted, SKColor colour)
    {
        if (tinted.Width != source.Width || tinted.Height != source.Height)
        {
            return $"is {tinted.Width}x{tinted.Height} where the texture is {source.Width}x{source.Height}";
        }

        for (var y = 0; y < source.Height; y++)
        {
            for (var x = 0; x < source.Width; x++)
            {
                var was = source.GetPixel(x, y);

                var expected = new SKColor(
                    (byte)(was.Red * colour.Red / 255),
                    (byte)(was.Green * colour.Green / 255),
                    (byte)(was.Blue * colour.Blue / 255),
                    was.Alpha);

                if (tinted.GetPixel(x, y) != expected) return $"reads {tinted.GetPixel(x, y)} at {x},{y} where the multiply gives {expected}";
            }
        }

        return null;
    }
}
