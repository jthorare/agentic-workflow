using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Core.Forge;

/// <summary>A pull request's diff digest (the readiness decision's diff key, issue 5222): every changed file with its status, rename source, line counts and patch, in forge order.</summary>
public static class PullDiff
{
    /// <summary>The digest, or null when the forge's file cap cut the list (the diff can't be read whole).</summary>
    /// <param name="files">The changed files.</param>
    /// <returns>The sha256, or null.</returns>
    public static string? Digest(PullFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.CapReached)
        {
            return null;
        }

        var b = new StringBuilder();
        foreach (var f in files.Files)
        {
            _ = b.Append(System.Globalization.CultureInfo.InvariantCulture, $"{f.Path}\u001f{f.PreviousPath}\u001f{f.Status}\u001f{f.Additions}\u001f{f.Deletions}\u001f{f.Patch ?? "\u0000"}\n");
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(b.ToString())));
    }
}
