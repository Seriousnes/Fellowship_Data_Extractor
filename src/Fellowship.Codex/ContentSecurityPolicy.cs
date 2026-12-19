using System.Security.Cryptography;
using System.Text;

using Fellowship.Codex.Services;
using Fellowship.SDK;

namespace Fellowship.Codex;

/// <summary>
/// The Content-Security-Policy header on every response. A response with its own policy, such as the
/// catalogue filter gate's fixed page, keeps it.
/// <para>
/// Scripts are the app's files and KaTeX. Styles also allow inline text, because the page's palette is a
/// <c>&lt;style&gt;</c> element and textures are <c>style</c> attributes. Images are the app's, data URIs
/// for the favicon, and the texture origin where textures have one.
/// </para>
/// </summary>
public sealed class ContentSecurityPolicy(RequestDelegate next, ITextureSource textures)
{
    /// <summary>Origin of the Turnstile script and of its challenge frame.</summary>
    public const string Turnstile = "https://challenges.cloudflare.com";

    /// <summary>Folder of the KaTeX version <c>js/codex.js</c> loads: its script, stylesheet and fonts.</summary>
    public const string Katex = "https://cdnjs.cloudflare.com/ajax/libs/KaTeX/0.16.11/";

    /// <summary>The one KaTeX script.</summary>
    public const string KatexScript = Katex + "katex.min.js";

    private const string Self = "'self'";

    private const string None = "'none'";

    private const string UnsafeInline = "'unsafe-inline'";

    private const string Data = "data:";

    private const string Probe = "probe";

    private readonly string policy = Page(textures);

    public Task InvokeAsync(HttpContext http)
    {
        http.Response.OnStarting(() =>
        {
            if (http.Response.Headers.ContentSecurityPolicy.Count == 0) http.Response.Headers.ContentSecurityPolicy = policy;

            return Task.CompletedTask;
        });

        return next(http);
    }

    /// <summary>Policy for every page, file and API response.</summary>
    public static string Page(ITextureSource textures) => Compose(
        scripts: [Self, KatexScript],
        styles: [Self, UnsafeInline, Katex],
        images: [Self, Data, .. Origin(textures)],
        fonts: [Self, Katex],
        frames: [None]);

    /// <summary>Policy for the gate's fixed page, with its one inline script.</summary>
    public static string Gate(string script, bool challenge)
    {
        if (!challenge) return Compose(scripts: [Self, Hash(script)], styles: [Self, UnsafeInline], images: [Self], fonts: [Self], frames: [None]);

        return Compose(scripts: [Self, Hash(script), Turnstile], styles: [Self, UnsafeInline], images: [Self], fonts: [Self], frames: [Turnstile]);
    }

    /// <summary>The <c>script-src</c> hash source of an inline script's text.</summary>
    /// <remarks>
    /// The browser hashes the text after the HTML parser turns each CR LF pair and each lone CR into LF. A
    /// script from a CRLF checkout therefore has the hash of its LF text.
    /// </remarks>
    public static string Hash(string script) =>
        $"'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(script.Replace("\r\n", "\n").Replace('\r', '\n'))))}'";

    // A folder texture is a path on this origin, and a stored texture has the storage origin.
    private static string[] Origin(ITextureSource textures)
    {
        if (!Uri.TryCreate(textures.Address(Probe, TextureSize.Small), UriKind.Absolute, out var address)) return [];

        if (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp) return [];

        return [address.GetLeftPart(UriPartial.Authority)];
    }

    private static string Compose(string[] scripts, string[] styles, string[] images, string[] fonts, string[] frames) =>
        string.Join("; ",
            $"default-src {Self}",
            $"script-src {string.Join(' ', scripts)}",
            $"style-src {string.Join(' ', styles)}",
            $"img-src {string.Join(' ', images)}",
            $"font-src {string.Join(' ', fonts)}",
            $"connect-src {Self}",
            $"frame-src {string.Join(' ', frames)}",
            $"object-src {None}",
            $"base-uri {Self}",
            $"form-action {Self}",
            $"frame-ancestors {None}");
}
