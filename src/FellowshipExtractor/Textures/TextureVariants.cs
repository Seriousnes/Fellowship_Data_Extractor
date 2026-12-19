using System.Security.Cryptography;
using System.Text;

using Fellowship.SDK;

using SkiaSharp;

namespace FellowshipExtractor.Textures;

public readonly record struct TextureVariant(TextureSize Size, byte[] Webp);

public static class TextureVariants
{
    private const string CompleteMarker = "complete";

    /// <summary>At lossless compression the quality is the encoder effort.</summary>
    private static readonly SKWebpEncoderOptions Options = new(SKWebpEncoderCompression.Lossless, quality: 100);

    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    private static readonly string Recipe = string.Join(
        ";",
        [
            $"SkiaSharp {PngCache.Version(typeof(SKBitmap))}",
            $"{Options.Compression}/{Options.Quality}",
            $"Crop/Top/{Sampling.Filter}/{Sampling.Mipmap}",
            .. TextureSizes.All.Select(size => $"{size}={TextureSizes.Pixels(size)}"),
        ]);

    public static string CacheFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FellowshipExtractor",
        "texture-variants",
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Recipe)))[..16]);

    public static IReadOnlyList<TextureVariant> Cached(byte[] png)
    {
        var folder = Path.Combine(CacheFolder, Convert.ToHexStringLower(SHA256.HashData(png)));

        if (File.Exists(Path.Combine(folder, CompleteMarker)))
        {
            return
            [
                .. TextureSizes.All
                    .Select(size => (Size: size, File: Path.Combine(folder, TextureSizes.Segment(size))))
                    .Where(entry => File.Exists(entry.File))
                    .Select(entry => new TextureVariant(entry.Size, File.ReadAllBytes(entry.File))),
            ];
        }

        var variants = Render(png);

        var staging = $"{folder}.{Guid.NewGuid():N}";
        Directory.CreateDirectory(staging);

        foreach (var variant in variants)
        {
            File.WriteAllBytes(Path.Combine(staging, TextureSizes.Segment(variant.Size)), variant.Webp);
        }

        File.WriteAllBytes(Path.Combine(staging, CompleteMarker), []);

        try
        {
            Directory.Move(staging, folder);
        }
        catch (IOException) when (Directory.Exists(folder))
        {
            Directory.Delete(staging, recursive: true);
        }

        return variants;
    }

    public static IReadOnlyList<TextureVariant> Render(byte[] png)
    {
        using var image = PixelImage.Load(png);

        List<TextureVariant> variants = [];

        foreach (var size in TextureSizes.All)
        {
            if (!TextureSizes.Fits(image.Width, image.Height, size)) continue;

            variants.Add(new TextureVariant(
                size, TextureSizes.Pixels(size) is { } pixels ? Square(image, pixels) : Encoded(image)));
        }

        return variants;
    }

    private static byte[] Square(SKBitmap image, int pixels)
    {
        var edge = Math.Min(image.Width, image.Height);

        using var top = new SKBitmap();
        image.ExtractSubset(top, SKRectI.Create((image.Width - edge) / 2, 0, edge, edge));

        if (edge == pixels) return Encoded(top);

        using var square = top.Resize(PixelImage.Info(pixels, pixels), Sampling)
            ?? throw new InvalidOperationException(
                $"The {image.Width}x{image.Height} image did not resize to {pixels} pixels.");

        return Encoded(square);
    }

    private static byte[] Encoded(SKBitmap image) =>
        PixelImage.Encoded(image, pixels => pixels.Encode(Options));
}
