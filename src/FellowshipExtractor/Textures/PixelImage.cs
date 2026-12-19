using SkiaSharp;

namespace FellowshipExtractor.Textures;

/// <summary>
/// Bitmaps of 8-bit RGBA with straight alpha. A premultiplied bitmap rounds the colour of each
/// translucent pixel.
/// </summary>
public static class PixelImage
{
    public const int Channels = 4;

    public static SKImageInfo Info(int width, int height) =>
        new(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);

    public static SKBitmap Load(byte[] encoded)
    {
        using var data = SKData.CreateCopy(encoded);
        using var codec = SKCodec.Create(data)
            ?? throw new InvalidDataException($"{encoded.Length} bytes are no image SkiaSharp decodes.");

        var image = new SKBitmap(Info(codec.Info.Width, codec.Info.Height));
        var result = codec.GetPixels(image.Info, image.GetPixels());

        if (result is SKCodecResult.Success) return image;

        image.Dispose();
        throw new InvalidDataException($"The image did not decode: {result}.");
    }

    /// <summary>The same bytes. SKBitmap.Copy clears the colour under a transparent pixel.</summary>
    public static SKBitmap Copy(SKBitmap image)
    {
        var copy = new SKBitmap(Info(image.Width, image.Height));
        image.GetPixelSpan().CopyTo(copy.GetPixelSpan());

        return copy;
    }

    internal static byte[] Encoded(SKBitmap image, Func<SKPixmap, SKData?> encode)
    {
        using var pixels = image.PeekPixels();
        using var data = encode(pixels)
            ?? throw new InvalidOperationException($"The {image.Width}x{image.Height} image did not encode.");

        return data.ToArray();
    }
}
