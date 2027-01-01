using System.Security.Cryptography;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>Packs on disk, one folder a run: 'proofs/staging/&lt;run&gt;/pack.json' with its signature beside it.</summary>
/// <param name="home">Sindri's folder.</param>
/// <param name="key">Signs the packs.</param>
internal sealed class FileProofPacks(ISindriHome home, ProofAttestationKey key) : IProofPacks
{
    internal const string PackFile = "pack.json";

    internal const string SignatureFile = "pack.sig";

    internal static string Root(ISindriHome home) => Path.Combine(home.Path, "proofs", "staging");

    internal static string DigestOf(ReadOnlySpan<byte> pack) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(pack));

    public ValueTask<Result<string>> Stage(BoardCardId card, string head, string run, ReadOnlyMemory<byte> pack, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (run is not { Length: > 0 and <= 100 }
            || !run.All(static ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')
            || pack.Length is 0 or > PackOutcomeExtractor.MaxBytes)
        {
            return ValueTask.FromResult<Result<string>>(SindriErrors.ProofHeadMismatch.With("The pack is empty, too large or has no usable name"));
        }

        try
        {
            var folder = Path.Combine(Root(home), run);
            OwnerOnly.EnsureDirectory(folder);
            var digest = DigestOf(pack.Span);
            OwnerOnly.WriteAtomically(Path.Combine(folder, PackFile), pack.Span);
            OwnerOnly.WriteAtomically(Path.Combine(folder, SignatureFile), key.Sign(card, head, digest, run));
            return ValueTask.FromResult<Result<string>>(digest);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult<Result<string>>(SindriErrors.ProofStoreUnusable.With(e.Message));
        }
    }
}
