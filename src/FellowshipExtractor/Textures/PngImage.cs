using SkiaSharp;

namespace FellowshipExtractor.Textures;

internal static class PngImage
{
    private static readonly SKPngEncoderOptions Options = new(SKPngEncoderFilterFlags.AllFilters, zLibLevel: 9);

    private static readonly string Identity =
        $"SkiaSharp {PngCache.Version(typeof(SKBitmap))};Rgba8888;{Options.FilterFlags}/{Options.ZLibLevel}";

    internal static byte[] Save(SKBitmap image) =>
        PngCache.Encoded(Identity, image.Width, image.Height, image.GetPixelSpan(), () =>
            PixelImage.Encoded(image, pixels => pixels.Encode(Options)));
}
