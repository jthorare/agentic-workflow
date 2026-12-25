using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Canvases;

/// <summary>Validates, cleans and hashes pages and enforces who may write or must read fenced (W39, #6098).</summary>
public static partial class CanvasRules
{
    /// <summary>The most UTF-8 bytes a cleaned page may hold (1 MiB).</summary>
    public const int MaxBytes = 1024 * 1024;
    /// <summary>The most blocks one page may hold.</summary>
    public const int MaxBlocks = 40;

    /// <summary>The closed allowlist of block kinds a page may carry.</summary>
    public static IReadOnlySet<string> BlockKinds { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "heading", "text", "table", "numbers", "checklist", "options", "note",
        "picture", "link", "cards", "diagram", "chart", "steps", "svg",
    };

    /// <summary>Validates, cleans SVGs, scrubs secrets and hashes a page before storage.</summary>
    public static Result<CanvasPage> Prepare(CanvasPage draft, ITextScrubber scrubber) =>
        throw new NotSupportedException($"CanvasRules.Prepare stub ({draft.Id}, {scrubber.GetType().Name})");

    /// <summary>True only for an absolute <c lang="text">https://</c> address with a host.</summary>
    public static bool IsSafeLink(string address) =>
        throw new NotSupportedException($"CanvasRules.IsSafeLink stub ({address})");

    /// <summary>True only for an inline base64 raster data image (never a network or file URL).</summary>
    public static bool IsSafePicture(string source) =>
        throw new NotSupportedException($"CanvasRules.IsSafePicture stub ({source})");

    /// <summary>True only for a 64-character lowercase SHA-256 hex digest.</summary>
    public static bool IsContentHash(string hash) =>
        throw new NotSupportedException($"CanvasRules.IsContentHash stub ({hash})");

    /// <summary>Checks whether <paramref name="caller"/> may write, mark or remove a page on <paramref name="card"/>.</summary>
    public static Result<Unit> CanWrite(CallerContext? caller, BoardCardId? card, bool ownsCard) =>
        throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture, $"CanvasRules.CanWrite stub ({caller?.Actor}, {card}, {ownsCard})"));

    /// <summary>True when reading a page must fence its text as untrusted data for an agent.</summary>
    public static bool NeedsFence(CallerContext? caller) =>
        throw new NotSupportedException($"CanvasRules.NeedsFence stub ({caller?.Actor})");
}
