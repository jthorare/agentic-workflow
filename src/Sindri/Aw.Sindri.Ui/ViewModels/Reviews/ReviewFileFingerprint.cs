using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Contracts.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// A short stamp of one file's diff (#5525 R2). A Viewed mark keeps the stamp it was made with; when the stamp changes (the author pushed a change to that file) the mark no longer holds,
/// as on GitHub. A push that leaves the file's diff alone keeps it.
/// </summary>
internal static class ReviewFileFingerprint
{
    /// <summary>The stamp of a file's diff.</summary>
    /// <param name="file">The file as served.</param>
    /// <returns>Twelve hex characters.</returns>
    internal static string Of(ReviewDiffFileView file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var text = string.Concat(file.Status, "\n", file.PreviousPath, "\n", file.Omitted, "\n", file.Additions, "/", file.Deletions, "\n", file.Patch);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)), 0, 6).ToLowerInvariant();
    }
}
