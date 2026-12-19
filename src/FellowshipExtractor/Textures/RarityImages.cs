using FellowshipExtractor.Extraction;

using SkiaSharp;

namespace FellowshipExtractor.Textures;

public readonly record struct RarityColour(string Rarity, SKColor Colour);

public static class RarityImages
{
    private static readonly float[] LinearByLevel =
        [.. Enumerable.Range(0, 256).Select(level => Linear(level / 255f))];

    public static IReadOnlyList<RarityColour> Ladder(Settings settings) =>
    [
        .. settings.Rarities.Select(rung => new RarityColour(rung.Name, Colour(settings, rung.Name))),
    ];

    public static byte[] Tint(SKBitmap texture, SKColor colour)
    {
        using var tinted = PixelImage.Copy(texture);

        var pixels = tinted.GetPixelSpan();

        for (var at = 0; at < pixels.Length; at += PixelImage.Channels)
        {
            pixels[at] = (byte)(pixels[at] * colour.Red / 255);
            pixels[at + 1] = (byte)(pixels[at + 1] * colour.Green / 255);
            pixels[at + 2] = (byte)(pixels[at + 2] * colour.Blue / 255);
        }

        return PngImage.Save(tinted);
    }

    public static byte[] Compose(SKBitmap icon, SKColor colour)
    {
        float red = LinearByLevel[colour.Red], green = LinearByLevel[colour.Green], blue = LinearByLevel[colour.Blue];

        using var composed = PixelImage.Copy(icon);

        var pixels = composed.GetPixelSpan();

        for (var at = 0; at < pixels.Length; at += PixelImage.Channels)
        {
            var coverage = pixels[at + 3] / 255f;

            pixels[at] = Encode(float.Lerp(LinearByLevel[pixels[at]], red, coverage));
            pixels[at + 1] = Encode(float.Lerp(LinearByLevel[pixels[at + 1]], green, coverage));
            pixels[at + 2] = Encode(float.Lerp(LinearByLevel[pixels[at + 2]], blue, coverage));
            pixels[at + 3] = byte.MaxValue;
        }

        return PngImage.Save(composed);
    }

    private static SKColor Colour(Settings settings, string rarity)
    {
        if (!settings.RarityColorRows.TryGetValue(rarity, out var row))
        {
            throw new InvalidOperationException(
                $"The settings name no colour row for {rarity}, so nothing says what colour its chrome and its " +
                "icons are drawn in.");
        }

        if (!settings.Colors.TryGetValue(row, out var hex))
        {
            throw new InvalidOperationException(
                $"{rarity} draws in {row}, and the named colour table does not hold it, so its chrome and " +
                "its icons would be composed against no colour at all.");
        }

        return SKColor.Parse(hex);
    }

    private static float Linear(float channel) =>
        channel <= 0.04045f ? channel / 12.92f : MathF.Pow((channel + 0.055f) / 1.055f, 2.4f);

    private static byte Encode(float linear)
    {
        var channel = linear <= 0.0031308f
            ? linear * 12.92f
            : (1.055f * MathF.Pow(linear, 1f / 2.4f)) - 0.055f;

        return (byte)Math.Clamp(MathF.Round(channel * 255f), 0f, 255f);
    }
}
