using System.Text;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Infrastructure.FixProofs;

internal sealed partial class FileProofStore
{
    private static readonly string[] _files = ["old.png", "new.png", "proofs.jsonl"];

    // The marker appears last. Readers and Freeze share the file lock with this writer.
    private async ValueTask<Result<Unit>> Publish(FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures,
        ProofCommit? commit, CancellationToken cancellationToken)
    {
        var folder = FolderOf(proof.Card);
        if (commit is null)
        {
            foreach (var side in proof.Pictures)
            {
                OwnerOnly.WriteAtomically(PictureOf(folder, side), pictures[side].Span);
            }

            await OwnerOnly.Append(Path.Combine(folder, "proofs.jsonl"),
                (byte[])[.. AwJson.Serialize(proof, _json), (byte)'\n'], cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }

        var marker = Path.Combine(folder, "pending");
        var history = Path.Combine(folder, "proofs.jsonl");
        // A crash before writing the marker may leave an uncommitted picture behind.
        Finish(folder, committed: false);
        var before = await Bytes(history, cancellationToken).ConfigureAwait(false);
        foreach (var side in proof.Pictures)
        {
            OwnerOnly.WriteAtomically(PictureOf(folder, side) + ".next", pictures[side].Span);
        }

        foreach (var ((side, key), png) in commit.Visuals ?? new Dictionary<(ProofSide, string), ReadOnlyMemory<byte>>())
        {
            OwnerOnly.WriteAtomically(Path.Combine(folder, ProofPng.NameOf(side, key)) + ".next", png.Span);
        }

        OwnerOnly.WriteAtomically(history + ".next", [.. before ?? [], .. AwJson.Serialize(proof, _json), (byte)'\n']);
        OwnerOnly.WriteAtomically(marker, Encoding.UTF8.GetBytes(commit.Key));
        var result = await commit.Append(proof, cancellationToken).ConfigureAwait(false);
        Finish(folder, result.IsSuccess);
        return result;
    }

    private async ValueTask<Result<Unit>> Recover(string folder, CancellationToken cancellationToken)
    {
        var marker = Path.Combine(folder, "pending");
        if (File.Exists(marker))
        {
            if (ledger is null)
            {
                return SindriErrors.ProofStoreUnusable.With("Cannot resolve a pending proof without its ledger");
            }

            var pending = await File.ReadAllTextAsync(marker, cancellationToken).ConfigureAwait(false);
            var recorded = await ledger.ByKey(pending, cancellationToken).ConfigureAwait(false);
            if (recorded.IsError)
            {
                return recorded.Error;
            }

            Finish(folder, recorded.Value is not null);
        }

        return Unit.Value;
    }

    // Renames are repeatable after a crash between pictures and history. Leave the marker until all files agree.
    private static void Finish(string folder, bool committed)
    {
        // why both before the history: a proof that can be read has its pictures
        string[] visuals = Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder, "visual-*.png.next").Select(static f => Path.GetFileName(f)[..^".next".Length])] : [];
        foreach (var name in (string[])[.. visuals, .. _files])
        {
            var path = Path.Combine(folder, name);
            if (committed && File.Exists(path + ".next"))
            {
                File.Move(path + ".next", path, overwrite: true);
            }
            else
            {
                File.Delete(path + ".next");
            }
        }

        File.Delete(Path.Combine(folder, "pending"));
    }
}
