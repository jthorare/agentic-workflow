using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>Seals a receipt: its digest covers every key, so the same review of the same diff by the same session is one receipt.</summary>
public static class ReviewReceipts
{
    /// <summary>The receipt with its digest; authors unverified (owner question q8).</summary>
    /// <param name="target">The pull request as the forge read it: repository id, number, base tip and head.</param>
    /// <param name="mergeBase">The merge base (the target's, known not null).</param>
    /// <param name="diffDigest">The diff digest.</param>
    /// <param name="reviewer">The reviewer's host-reported session and its launch's provider.</param>
    /// <param name="findings">The findings the reviewer raised, sealed in order.</param>
    /// <returns>The sealed receipt.</returns>
    public static ReviewReceipt Seal(ObservedPullTarget target, string mergeBase, string diffDigest, ReceiptReviewer reviewer, IReadOnlyList<ReceiptFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(reviewer);
        ArgumentNullException.ThrowIfNull(findings);
        var lines = new List<string> { target.RepoId.ToString(CultureInfo.InvariantCulture), target.Number.ToString(CultureInfo.InvariantCulture), target.BaseTip, mergeBase, target.Head, diffDigest, reviewer.Session, reviewer.Provider, "authors-unverified" };
        lines.AddRange(findings.Select(f => string.Join('\u001f', f.FindingId.Value, f.LineageKey, f.Target, f.Title)));
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));
        return new ReviewReceipt(target.RepoId, target.Number, target.BaseTip, mergeBase, target.Head, diffDigest, reviewer.Session, digest, AuthorsVerified: false, reviewer.Provider, [.. findings]);
    }
}
