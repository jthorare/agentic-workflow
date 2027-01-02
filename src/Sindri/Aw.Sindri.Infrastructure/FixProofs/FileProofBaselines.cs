using System.Security.Cryptography;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>Accepted pictures on disk: 'proofs/baselines/&lt;owner--name&gt;/&lt;key&gt;.png', which only this user can read.</summary>
/// <param name="home">Sindri's folder.</param>
internal sealed class FileProofBaselines(ISindriHome home) : IProofBaselines
{
    private const string Extension = ".png";

    public async ValueTask<Result<string?>> Accept(string repo, string key, ReadOnlyMemory<byte> png, CancellationToken cancellationToken)
    {
        if (FolderOf(repo) is not { } folder || !ProofVisualRules.IsKey(key) || !ProofPng.IsPicture(png.Span))
        {
            return SindriErrors.ProofBaselineNotEligible.With("The repository or the screen has no name that can name a file, "
                + "or the picture is no PNG of at most 5 MiB");
        }

        try
        {
            var replaced = await ProofPng.Read(folder, key + Extension, cancellationToken).ConfigureAwait(false);
            OwnerOnly.EnsureDirectory(folder);
            OwnerOnly.WriteAtomically(Path.Combine(folder, key + Extension), png.Span);
            return Results.Success(replaced is { } old ? Convert.ToHexStringLower(SHA256.HashData(old.Span)) : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ProofStoreUnusable.With(e.Message);
        }
    }

    public async ValueTask<Result<int>> SnapshotForRepo(string repo, string folder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(folder);
        try
        {
            OwnerOnly.EnsureDirectory(folder);
            var copied = 0;
            var kept = FolderOf(repo) ?? string.Empty;   // a repository without a name has no accepted pictures
            foreach (var key in Directory.Exists(kept) ? Directory.EnumerateFiles(kept, "*" + Extension).Select(Path.GetFileNameWithoutExtension) : [])
            {
                if (ProofVisualRules.IsKey(key) && await ProofPng.Read(kept, key + Extension, cancellationToken).ConfigureAwait(false) is { } png)
                {
                    var copy = Path.Combine(folder, key + Extension);
                    OwnerOnly.WriteAtomically(copy, png.Span);
                    ReadOnly(copy, UnixFileMode.UserRead);
                    copied++;
                }
            }

            ReadOnly(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            return copied;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ProofStoreUnusable.With(e.Message);
        }
    }

    private static void ReadOnly(string path, UnixFileMode mode)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, mode);
        }
    }

    private string? FolderOf(string repo) => ProofVisualRules.RepoSlug(repo) is { } slug ? Path.Combine(home.Path, "proofs", "baselines", slug) : null;
}
