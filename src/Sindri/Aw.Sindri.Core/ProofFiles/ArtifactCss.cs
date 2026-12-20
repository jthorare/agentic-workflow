using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.ProofFiles;

/// <summary>Cleans the CSS of an SVG or HTML proof: no import, no remote url(), no script hook. Anything it can't read with certainty is dropped whole.</summary>
internal static partial class ArtifactCss
{
    /// <summary>The CSS with every remote reference removed, or null when the whole text must go.</summary>
    /// <param name="css">The CSS text.</param>
    internal static string? Clean(string css)
    {
        // why: a CSS escape (\75rl) hides a keyword from every scan below, so the text with one in it is not kept
        if (css.Contains('\\', StringComparison.Ordinal))
        {
            return null;
        }

        var text = Comments.Replace(css, " ");
        text = Import.Replace(text, " ");
        text = FontFace.Replace(text, " ");
        text = Url.Replace(text, static m => SafeTarget(m.Groups["t"].Value) ? m.Value : "none");
        if (HasOpenUrl(text))
        {
            return null;
        }

        foreach (var banned in _banned.Concat(_imageFunctions))
        {
            if (text.Contains(banned, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return text;
    }

    /// <summary>True when the text holds no url() but a local #id or a safe data image.</summary>
    /// <param name="value">An attribute value.</param>
    internal static bool UrlsAreLocal(string value) => !_imageFunctions.Any(f => value.Contains(f, StringComparison.OrdinalIgnoreCase)) && Url.Matches(value).All(static m => SafeTarget(m.Groups["t"].Value)) && !HasOpenUrl(value);

    /// <summary>True when the target is a fragment of the same file or a data image of a raster type.</summary>
    /// <param name="target">The text inside url(...) or an href.</param>
    internal static bool SafeTarget(string target)
    {
        var t = Strip(target);
        return t.StartsWith('#') || DataImage.IsMatch(t);
    }

    /// <summary>The text without whitespace and control characters (a browser ignores them inside a scheme).</summary>
    /// <param name="text">The text.</param>
    internal static string Strip(string text) => string.Concat(text.Where(static c => c is > ' ' and not '\u007f'));

    private static bool HasOpenUrl(string value) => Url.Replace(value, "").Contains("url(", StringComparison.OrdinalIgnoreCase);

    private static readonly string[] _banned = ["expression(", "javascript:", "vbscript:", "behavior:", "-moz-binding", "@import"];

    // why: these take a quoted remote target without url(), so the url() rule cannot see it
    private static readonly string[] _imageFunctions = ["image-set(", "cross-fade(", "element(", "src("];

    [GeneratedRegex(@"/\*.*?(\*/|\z)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Comments { get; }

    [GeneratedRegex(@"@import[^;]*(;|\z)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase | RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Import { get; }

    [GeneratedRegex(@"@font-face\s*\{[^}]*\}", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase | RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FontFace { get; }

    [GeneratedRegex(@"url\(\s*(?<q>['""]?)(?<t>[^)'""]*)\k<q>\s*\)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Url { get; }

    [GeneratedRegex(@"\Adata:image/(png|jpeg|jpg|gif|webp);base64,[A-Za-z0-9+/=]*\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DataImage { get; }
}
