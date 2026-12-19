using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse_Conversion.Options;
using CUE4Parse_Conversion.Textures;
using SkiaSharp;

namespace FellowshipExtractor.Textures;

public readonly record struct TextureBytes(
    byte[]? Content, int Width, int Height, string? PixelFormat, string? Error)
{
    public bool HasContent => Content is not null;
}

public static class TextureExporter
{
    private static readonly string Identity =
        $"CUE4Parse-Conversion {PngCache.Version(typeof(TextureEncoder))};" +
        $"SkiaSharp {PngCache.Version(typeof(SKBitmap))};png";

    public static TextureBytes Export(UTexture texture, ETextureFormat format)
    {
        var pixelFormat = texture.Format.ToString();
        var options = new ExportOptions(
            texturePlatform: ETexturePlatform.DesktopMobile, textureFormat: format, exportHdrTexturesAsHdr: false);

        try
        {
            var decoded = texture.Decode(options);
            if (decoded is null)
            {
                return new TextureBytes(null, 0, 0, pixelFormat, "decoder returned nothing");
            }

            byte[]? Encode() => decoded.Encode(options, out _);

            var bytes = format is ETextureFormat.Png
                ? PngCache.Encoded(
                    $"{Identity};{decoded.PixelFormat}",
                    decoded.Width, decoded.Height, decoded.Data, () => Encode() ?? [])
                : Encode();

            if (bytes is null or { Length: 0 })
            {
                return new TextureBytes(
                    null, decoded.Width, decoded.Height, pixelFormat, "encoder produced no bytes");
            }

            return new TextureBytes(bytes, decoded.Width, decoded.Height, pixelFormat, null);
        }
        catch (Exception ex)
        {
            return new TextureBytes(null, 0, 0, pixelFormat, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    public static UTexture2D? Load(AbstractFileProvider provider, string objectPath)
    {
        var dot = objectPath.LastIndexOf('.');
        var package = dot >= 0 ? objectPath[..dot] : objectPath;
        return provider.TryLoadPackageObject<UTexture2D>(package, out var texture) ? texture : null;
    }
}
