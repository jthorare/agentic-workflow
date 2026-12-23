using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.ProofFiles;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.AttachArtifact;

/// <summary>
/// Sanitizes every file, then posts one comment keyed by the SHA-256 of the sanitized set, so a second run of the same set posts nothing (<see cref="PullDelivery.AlreadyDelivered"/>).
/// The owner or an in-process workflow may attach; an agent session is refused (SND-AUTH-002), as a proof posted under the owner's credential is the owner's word.
/// One bad file refuses the call before the forge is touched. Nothing is uploaded anywhere but the comment text.
/// </summary>
/// <param name="callers">The current caller.</param>
/// <param name="pulls">The forge port; its adapter redacts the comment text again.</param>
/// <param name="scrubber">Takes secrets out of text proofs.</param>
internal sealed class AttachArtifactService(ICallerContextAccessor callers, IPullRequests pulls, ITextScrubber scrubber) : IService<AttachArtifactRequest, AttachArtifactResponse>
{
    /// <summary>The most characters of one proof the comment embeds (60 KB).</summary>
    internal const int InlineLimit = 60 * 1024;

    /// <summary>The most characters the embedded code blocks may add up to; the forge caps a comment at 65,536 and the table and footer need room.</summary>
    internal const int CommentBudget = 56_000;

    /// <summary>The most files one attach takes, so the table rows alone can't fill the comment.</summary>
    internal const int MaxFiles = 50;

    private const int FixedCost = 600;   // header, footer, marker
    private const int RowCost = 170;     // a table row without the name: kind, size, the 64-hex digest and the markup
    private const int BlockCost = 120;   // the label and the two fences of an embedded proof, without a long backtick run

    public async ValueTask<Result<AttachArtifactResponse>> Handle(AttachArtifactRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current?.Class is not (CallerClass.Human or CallerClass.Session or CallerClass.Service))
        {
            return SindriErrors.AuthRefused.With("Attaching a proof is the owner's or a workflow's to do; a session can't (fix: ask the owner to run 'sindri artifact attach')");
        }

        var link = Link(request.Pr, request.Repo);
        var proofs = link.IsError ? link.Error : Sanitize(request.Files);
        if (proofs.IsError)
        {
            return proofs.Error;
        }

        var marker = "sindri-artifact:" + SetDigest(proofs.Value);
        var shown = Embedded(proofs.Value);
        var posted = await pulls.Reply(new PullReply(link.Value, "pull", Comment(proofs.Value, shown, marker), marker), cancellationToken).ConfigureAwait(false);
        if (posted.IsError)
        {
            return posted.Error;
        }

        var listed = proofs.Value.Select(p => new AttachedProof(p.Name, p.Kind.ToString().ToUpperInvariant().ToLowerInvariant(), p.Content.Length, p.Sha256, shown.Contains(p))).ToList();
        return new AttachArtifactResponse(link.Value, marker, posted.Value == PullDelivery.Delivered, listed);
    }

    private static Result<string> Link(string pr, string? repo)
    {
        if (pr.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return pr;
        }

        if (!int.TryParse(pr, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1)
        {
            return SindriErrors.InvalidInput.With($"'{Short(pr)}' isn't a pull request number or link");
        }

        var parts = repo?.Split('/');
        return parts is [{ Length: > 0 } owner, { Length: > 0 } name] && !owner.Any(char.IsWhiteSpace) && !name.Any(char.IsWhiteSpace)
            ? string.Create(CultureInfo.InvariantCulture, $"https://github.com/{owner}/{name}/pull/{number}")
            : SindriErrors.InvalidInput.With("a pull request number needs --repo owner/name (or pass the pull request's link)");
    }

    private Result<IReadOnlyList<SanitizedArtifact>> Sanitize(IReadOnlyList<AttachedFile> files)
    {
        if (files is not { Count: > 0 })
        {
            return SindriErrors.InvalidInput.With("attach at least one file");
        }

        if (files.Count > MaxFiles)
        {
            return SindriErrors.InvalidInput.With($"attach at most {MaxFiles} files at once (got {files.Count})");
        }

        var cleaned = new List<SanitizedArtifact>(files.Count);
        foreach (var file in files)
        {
            var bytes = new byte[(file.ContentBase64.Length * 3 / 4) + 3];
            if (!Convert.TryFromBase64String(file.ContentBase64, bytes, out var written))
            {
                return SindriErrors.InvalidInput.With($"'{Short(file.Name)}' isn't base64");
            }

            var one = ArtifactSanitizer.Sanitize(file.Name, bytes.AsSpan(0, written), scrubber);
            if (one.IsError)
            {
                return one.Error;
            }

            cleaned.Add(one.Value);
        }

        return cleaned;
    }

    private static string SetDigest(IReadOnlyList<SanitizedArtifact> proofs)
    {
        var lines = proofs.Select(static p => p.Name + ":" + p.Sha256).Order(StringComparer.Ordinal);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));
    }

    private static bool Embeddable(SanitizedArtifact proof) => proof.Kind != ArtifactKind.Png && proof.Content.Length <= InlineLimit;

    // why: the budget counts the real comment: a fixed header and footer, one table row per proof (its name is up to the caller) and, for each embedded proof, its name, its text and the fences around it.
    // Proofs are embedded in the order given while the running total stays in the budget; a proof that does not fit is listed only, and the comment says so
    private static HashSet<SanitizedArtifact> Embedded(IReadOnlyList<SanitizedArtifact> proofs)
    {
        var shown = new HashSet<SanitizedArtifact>();
        var used = FixedCost + proofs.Sum(static p => p.Name.Length + RowCost);
        foreach (var p in proofs.Where(Embeddable))
        {
            var cost = p.Content.Length + p.Name.Length + BlockCost + (2 * LongestRun(Encoding.UTF8.GetString(p.Content.Span), '`'));
            if (used + cost <= CommentBudget)
            {
                used += cost;
                _ = shown.Add(p);
            }
        }

        return shown;
    }

    private static string Comment(IReadOnlyList<SanitizedArtifact> proofs, HashSet<SanitizedArtifact> shown, string marker)
    {
        var sb = new StringBuilder("**Visual proofs attached by Sindri**\n\n| File | Kind | Size | SHA-256 |\n|---|---|---|---|\n");
        foreach (var p in proofs)
        {
            _ = sb.Append(CultureInfo.InvariantCulture, $"| `{p.Name}` | {p.Kind.ToString().ToUpperInvariant().ToLowerInvariant()} | {p.Content.Length} bytes | `{p.Sha256}` |\n");
        }

        foreach (var p in proofs.Where(shown.Contains))
        {
            var text = Encoding.UTF8.GetString(p.Content.Span);
            var fence = new string('`', Math.Max(3, LongestRun(text, '`') + 1));
            var language = p.Kind == ArtifactKind.Svg ? "svg" : "html";
            _ = sb.Append(CultureInfo.InvariantCulture, $"\n`{p.Name}` (sanitized):\n\n{fence}{language}\n{text}\n{fence}\n");
        }

        var cut = proofs.Count(Embeddable) - shown.Count;
        if (cut > 0)
        {
            _ = sb.Append(CultureInfo.InvariantCulture, $"\n{cut} more SVG or HTML file(s) are listed only: the comment size limit left no room to embed them.\n");
        }

        _ = sb.Append("\nImages are listed, not embedded: a comment can't carry an upload. SVG and HTML under 60 KB are shown as sanitized code.\n\n<!-- ").Append(marker).Append(" -->");
        return sb.ToString();
    }

    private static int LongestRun(string text, char c)
    {
        int best = 0, run = 0;
        foreach (var ch in text)
        {
            run = ch == c ? run + 1 : 0;
            best = Math.Max(best, run);
        }

        return best;
    }

    private static string Short(string text) => SafeText.Line(SafeText.Escape(text), 80);
}
