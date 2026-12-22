using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.ProofFiles;

/// <summary>
/// Makes a visual proof safe to post (control plane hardening PR 6). A PNG passes unchanged after its magic bytes check. An SVG is parsed as XML (a DOCTYPE is refused)
/// and rebuilt from an element and attribute allowlist; an HTML page is rewritten tag by tag from an allowlist. Scripts, event handlers, foreignObject, links, frames,
/// styles with imports and every URI that isn't a same-file fragment or a raster data image are gone. Text then passes through the scrubber, so a secret in a screenshot's
/// text layer never leaves. It covers what a viewer could run or fetch; it does not judge what the picture shows. Over <see cref="MaxBytes"/> is refused.
/// </summary>
public static class ArtifactSanitizer
{
    /// <summary>The most bytes one proof may have (5 MiB).</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    private static readonly byte[] _pngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Sanitizes one file.</summary>
    /// <param name="name">The file name; its extension (png, svg, html, htm) picks the kind.</param>
    /// <param name="content">The file's bytes.</param>
    /// <param name="scrubber">Takes secrets out of text proofs.</param>
    /// <returns>The sanitized proof, or SND-CLI-003 when the file is too big, of an unknown kind or not what its name says.</returns>
    public static Result<SanitizedArtifact> Sanitize(string name, ReadOnlySpan<byte> content, ITextScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(scrubber);
        var safeName = SafeName(name);
        if (content.Length > MaxBytes)
        {
            return SindriErrors.InvalidInput.With($"'{safeName}' is {content.Length} bytes; the limit is {MaxBytes} (fix: attach a smaller file)");
        }

        if (KindOf(safeName) is not { } kind)
        {
            return SindriErrors.InvalidInput.With($"'{safeName}' isn't a .png, .svg or .html file");
        }

        if (kind == ArtifactKind.Png)
        {
            return content.StartsWith(_pngMagic)
                ? new SanitizedArtifact(safeName, kind, content.ToArray(), Digest(content))
                : SindriErrors.InvalidInput.With($"'{safeName}' is not a PNG (its first bytes are wrong)");
        }

        return Text(safeName, kind, content, scrubber);
    }

    private static Result<SanitizedArtifact> Text(string name, ArtifactKind kind, ReadOnlySpan<byte> content, ITextScrubber scrubber)
    {
        string text;
        try
        {
            text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(content);
        }
        catch (DecoderFallbackException)
        {
            return SindriErrors.InvalidInput.With($"'{name}' is not UTF-8 text");
        }

        var cleaned = kind == ArtifactKind.Svg ? ArtifactSvg.Clean(text.TrimStart('\uFEFF')) : ArtifactHtml.Clean(text);
        if (cleaned is null)
        {
            return SindriErrors.InvalidInput.With($"'{name}' is not a well-formed SVG without a DOCTYPE");
        }

        var bytes = Encoding.UTF8.GetBytes(scrubber.Scrub(cleaned));
        return new SanitizedArtifact(name, kind, bytes, Digest(bytes));
    }

    private static ArtifactKind? KindOf(string name)
    {
        var dot = name.LastIndexOf('.');
        return (dot < 0 ? "" : name[dot..].ToUpperInvariant().ToLowerInvariant()) switch
        {
            ".png" => ArtifactKind.Png,
            ".svg" => ArtifactKind.Svg,
            ".html" or ".htm" => ArtifactKind.Html,
            _ => null,
        };
    }

    private static string Digest(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // why: the name ends up in a PR comment, so it keeps only plain characters and never a path
    private static string SafeName(string name)
    {
        var leaf = name[(name.LastIndexOfAny(['/', '\\']) + 1)..];
        var kept = string.Concat(leaf.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or ' ' ? c : '_'));
        return kept.Length > 100 ? kept[^100..] : kept;
    }
}
