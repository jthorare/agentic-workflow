using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Infrastructure.Text;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>
/// <see cref="IProofStore"/> as owner-only files: <c language="text">$AW_SINDRI_HOME/proofs/cards/&lt;card&gt;/check.json</c> is the card's check, <c language="text">proofs.jsonl</c> holds a line per
/// proof with the newest last, <c language="text">starts</c> a line per start, and <c language="text">old.png</c> and <c language="text">new.png</c> are the newest proof's pictures. A proof's line is written after its pictures.
/// </summary>
/// <param name="home">Sindri's home.</param>
/// <param name="ledger">Resolves an interrupted write after restart.</param>
/// <param name="key">Signed the packs of this process; null takes a key that signed none, so no pack is accepted.</param>
internal sealed partial class FileProofStore(ISindriHome home, ILedgerStore? ledger = null, ProofAttestationKey? key = null) : IProofStore, IDisposable
{
    private static readonly RedactingScrubber _scrubber = new(Redactor.Default);
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(ProofJsonContext.Default);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public void Dispose() => _gate.Dispose();

    public ValueTask<Result<FrozenProofCheck?>> Check(BoardCardId card, CancellationToken cancellationToken) =>
        Try(() => ReadCheck(card, cancellationToken), cancellationToken);

    private async ValueTask<Result<FrozenProofCheck?>> ReadCheck(BoardCardId card, CancellationToken cancellationToken)
    {
        var parsed = Parse<FrozenProofCheck>(await Bytes(Path.Combine(FolderOf(card), "check.json"), cancellationToken).ConfigureAwait(false));
        if (parsed.IsSuccess && parsed.Value is { } check &&
            (check.Card != card || check.Script is null || !string.Equals(check.Hash, FrozenProofCheck.HashOf(check.Script), StringComparison.Ordinal)))
        {
            return SindriErrors.ProofCheckInvalid.With("The stored check does not match its card and SHA-256 digest");
        }

        return parsed;
    }

    public ValueTask<Result<Unit>> Freeze(FrozenProofCheck check, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(check);
        return Try(() =>
        {
            var folder = FolderOf(check.Card);
            OwnerOnly.EnsureDirectory(folder);
            OwnerOnly.WriteAtomically(Path.Combine(folder, "check.json"), AwJson.Serialize(check, _json));
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }, cancellationToken);
    }

    public ValueTask<Result<Unit>> Begin(BoardCardId card, DateTimeOffset at, CancellationToken cancellationToken) => Try<Unit>(async () =>
    {
        var folder = FolderOf(card);
        OwnerOnly.EnsureDirectory(folder);
        await OwnerOnly.Append(Path.Combine(folder, "starts"), Encoding.UTF8.GetBytes(at.ToString("O", CultureInfo.InvariantCulture) + "\n"), cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }, cancellationToken);

    public ValueTask<Result<ProofHistory>> History(BoardCardId card, CancellationToken cancellationToken) => Try(() => All(card, cancellationToken), cancellationToken);

    public ValueTask<Result<Unit>> Add(FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures, CancellationToken cancellationToken) =>
        Add(proof, pictures, commit: null, cancellationToken);

    public ValueTask<Result<Unit>> Add(FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures,
        ProofCommit? commit, CancellationToken cancellationToken) =>
        Try(() => Save(proof, pictures, commit, cancellationToken), cancellationToken);

    private async ValueTask<Result<Unit>> Save(FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures,
        ProofCommit? commit, CancellationToken cancellationToken)
    {
        var folder = FolderOf(proof.Card);
        var recovered = await Recover(folder, cancellationToken).ConfigureAwait(false);
        if (recovered.IsError)
        {
            return recovered.Error;
        }

        var validated = await Validate(proof, cancellationToken).ConfigureAwait(false);
        if (validated.IsError)
        {
            return validated.Error;
        }

        OwnerOnly.EnsureDirectory(folder);
        if (commit is { Reuse: true })
        {
            await OwnerOnly.Append(Path.Combine(folder, "starts"), "reused\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }

        if (!HasItsPictures(proof, commit?.Visuals))
        {
            return SindriErrors.ProofHeadMismatch.With("The pictures of the screens are not the ones that the proof names");
        }

        var clean = ProofOutcomeRules.Scrub(proof, _scrubber);
        if (!ProofOutcomeRules.Valid(clean.Outcomes))
        {
            return SindriErrors.ProofOutcomeMissing.With("The redacted evidence exceeds the outcome limits");
        }

        return await Publish(clean, pictures, commit, cancellationToken).ConfigureAwait(false);
    }

    // Freeze takes this same gate. A replacement cannot slip between this read and the append.
    private async ValueTask<Result<Unit>> Validate(FixProof proof, CancellationToken cancellationToken)
    {
        if (!ProofOutcomeRules.Valid(proof.Outcomes))
        {
            return SindriErrors.ProofOutcomeMissing.With("Invalid comparison fields or evidence reference");
        }

        if (proof.Kind == ProofKind.VerificationPack)
        {
            return await ValidatePack(proof, cancellationToken).ConfigureAwait(false);
        }

        var check = await ReadCheck(proof.Card, cancellationToken).ConfigureAwait(false);
        return check.IsError ? check.Error
            : proof.Kind != ProofKind.FixCheck || !string.Equals(check.Value?.Hash, proof.CheckHash, StringComparison.Ordinal)
                || ProofRules.Decide(proof.Runs).Verdict != proof.Verdict
            ? SindriErrors.ProofCheckInvalid.With("The check or runs changed during the proof. Start the proof again")
            : Unit.Value;
    }

    public ValueTask<Result<ReadOnlyMemory<byte>?>> Picture(BoardCardId card, ProofSide side, CancellationToken cancellationToken) => Try(async () =>
    {
        var kept = await All(card, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        // why: a picture of an earlier proof may still lie there
        var bytes = kept.Value.Newest?.Pictures.Contains(side) == true ? await Bytes(PictureOf(FolderOf(card), side), cancellationToken).ConfigureAwait(false) : null;
        return Results.Success(bytes is null ? default(ReadOnlyMemory<byte>?) : new ReadOnlyMemory<byte>(bytes));   // why default: a bare null turns into an empty picture
    }, cancellationToken);

    public ValueTask<Result<ReadOnlyMemory<byte>?>> Picture(BoardCardId card, ProofSide side, string key, CancellationToken cancellationToken) =>
        Try(async () =>
    {
        var kept = await All(card, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error
            // why by the proof's own list: no other text becomes a file name
            : Results.Success(kept.Value.Newest?.VisualBaselines?.Any(v => v.BaselineKey == key) == true
                ? await ProofPng.Read(FolderOf(card), ProofPng.NameOf(side, key), cancellationToken).ConfigureAwait(false)
                : null);
    }, cancellationToken);

    private static string PictureOf(string folder, ProofSide side) => Path.Combine(folder, side == ProofSide.Old ? "old.png" : "new.png");

    private static async ValueTask<byte[]?> Bytes(string path, CancellationToken cancellationToken) =>
        File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false) : null;

    private static Result<T?> Parse<T>(byte[]? bytes)
        where T : class
    {
        if (bytes is null)
        {
            return Results.Success<T?>(value: null);
        }

        var parsed = AwJson.Deserialize<T>(bytes, _json);
        return parsed.IsError ? SindriErrors.ProofStoreUnusable.With(parsed.Error.Message) : parsed.Value;
    }

    private static async ValueTask<string[]> Lines(string path, CancellationToken cancellationToken) =>
        File.Exists(path) ? [.. (await File.ReadAllLinesAsync(path, cancellationToken).ConfigureAwait(false)).Where(static l => l.Length > 0)] : [];

    private async ValueTask<Result<ProofHistory>> All(BoardCardId card, CancellationToken cancellationToken)
    {
        var recovered = await Recover(FolderOf(card), cancellationToken).ConfigureAwait(false);
        if (recovered.IsError)
        {
            return recovered.Error;
        }

        List<FixProof> proofs = [];
        foreach (var line in await Lines(Path.Combine(FolderOf(card), "proofs.jsonl"), cancellationToken).ConfigureAwait(false))
        {
            var proof = Parse<FixProof>(Encoding.UTF8.GetBytes(line));
            if (proof.IsError)
            {
                return proof.Error;
            }

            if (proof.Value is not { Runs: { } runs } entry || entry.Card != card || !ProofOutcomeRules.Valid(entry.Outcomes)
                || !(entry.Kind == ProofKind.FixCheck ? ProofRules.Decide(runs).Verdict == entry.Verdict : ValidPackRow(entry)))
            {
                return SindriErrors.ProofStoreUnusable.With("The saved verdict does not match the card and runs");
            }

            proofs.Add(entry);
        }

        // why only the newest: a newer proof's pictures replace the older ones
        if (proofs is [.., { Pictures.Count: > 0 } newest])
        {
            proofs[^1] = newest with { ArtifactPruned = newest.Pictures.Any(side => !File.Exists(PictureOf(FolderOf(card), side))) };
        }

        var starts = await Lines(Path.Combine(FolderOf(card), "starts"), cancellationToken).ConfigureAwait(false);
        var reused = starts.Count(static line => string.Equals(line, "reused", StringComparison.Ordinal));
        return new ProofHistory(proofs, starts.Length - reused) { Reused = reused };
    }

    private async ValueTask<Result<T>> Try<T>(Func<ValueTask<Result<T>>> work, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await work().ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ProofStoreUnusable.With(e.Message);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private string FolderOf(BoardCardId card) => Path.Combine(home.Path, "proofs", "cards", card.Value);
}
