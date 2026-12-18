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
    /// <param name="reviewerSession">The reviewer's host-reported session id.</param>
    /// <returns>The sealed receipt.</returns>
    public static ReviewReceipt Seal(ObservedPullTarget target, string mergeBase, string diffDigest, string reviewerSession)
    {
        ArgumentNullException.ThrowIfNull(target);
        var text = string.Join('\n', target.RepoId.ToString(CultureInfo.InvariantCulture), target.Number.ToString(CultureInfo.InvariantCulture), target.BaseTip, mergeBase, target.Head, diffDigest, reviewerSession, "authors-unverified");
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        return new ReviewReceipt(target.RepoId, target.Number, target.BaseTip, mergeBase, target.Head, diffDigest, reviewerSession, digest, AuthorsVerified: false);
    }
}
