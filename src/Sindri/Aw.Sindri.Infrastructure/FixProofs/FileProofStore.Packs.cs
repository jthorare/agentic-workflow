using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Infrastructure.FixProofs;

internal sealed partial class FileProofStore
{
    // FileProofPacks owns proofs/staging/<run>/. No caller-supplied path is opened.
    private async ValueTask<Result<Unit>> ValidatePack(FixProof proof, CancellationToken cancellationToken)
    {
        if (!proof.Outcomes.Any(static o => o.Kind == ProofOutcomeKind.Objective))
        {
            return SindriErrors.ProofOutcomeMissing.With(
                "Missing objective evidence (fix: emit at least one objective before->after or invariant ProofOutcome)");
        }

        var mismatch = SindriErrors.ProofHeadMismatch.With("Pack, runner or head mismatch (fix: re-run proof on live PR HEAD)");
        if (!ValidPackRow(proof) || proof.Provenance is not { } provenance)
        {
            return mismatch;
        }

        var run = provenance[ProofSources.Prefix.Length..];
        var folder = Path.Combine(FileProofPacks.Root(home), run);
        var pack = await CanonicalProofPath.Read(folder, FileProofPacks.PackFile, PackOutcomeExtractor.MaxBytes, cancellationToken).ConfigureAwait(false);
        var signature = await CanonicalProofPath.Read(folder, FileProofPacks.SignatureFile, 64, cancellationToken).ConfigureAwait(false);
        if (pack.IsError || signature.IsError || key is null)
        {
            return mismatch;
        }

        // why the signature: any program of this user can write the folder, and only this process has the key
        var digest = FileProofPacks.DigestOf(pack.Value);
        return string.Equals(proof.PackDigest, digest, StringComparison.Ordinal) && key.Holds(signature.Value, proof.Card, proof.NewCommit, digest, run)
            && MatchesPack(pack.Value, proof) ? Unit.Value : mismatch;
    }

    private static bool ValidPackRow(FixProof proof) =>
        proof.Kind == ProofKind.VerificationPack && proof.Verdict == ProofVerdict.Fixed
        && proof.Outcomes.Any(static o => o.Kind == ProofOutcomeKind.Objective)
        && FixProof.IsCommit(proof.NewCommit)
        && (proof.VisualBaselines is null
            || (proof.VisualBaselines.Count <= ProofVisualRules.MaxVisuals && proof.VisualBaselines.All(static v => ProofVisualRules.IsKey(v.BaselineKey))))
        && ValidSource(proof.PackDigest, proof.Provenance);

    private static bool ValidSource(string? packDigest, string? provenance) =>
        packDigest is { Length: 71 } digest && digest.StartsWith("sha256:", StringComparison.Ordinal)
        && digest[7..].All(char.IsAsciiHexDigitLower)
        && provenance is { Length: <= 128 } source
        && source.Length > ProofSources.Prefix.Length && source.StartsWith(ProofSources.Prefix, StringComparison.Ordinal)
        && source[ProofSources.Prefix.Length..].All(static ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_');

    private static bool MatchesPack(byte[] bytes, FixProof proof)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object && Field(root, "schema", "evidence-pack/v1")
                && Field(root, "card_id", proof.Card.Value) && Field(root, "head", proof.NewCommit) && Field(root, "verdict", "PASS")
                && MatchesEvidence(root, proof);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool MatchesEvidence(JsonElement root, FixProof proof) =>
        root.TryGetProperty("outcomes", out var outcomes) && outcomes.ValueKind == JsonValueKind.Array
        && outcomes.GetArrayLength() == proof.Outcomes.Count
        && outcomes.EnumerateArray().Zip(proof.Outcomes).All(static pair => MatchesOutcome(pair.First, pair.Second))
        && MatchesVisuals(root, proof)
        && (!root.TryGetProperty("needs_subjective", out var needs) || needs.ValueKind == JsonValueKind.False
            || (needs.ValueKind == JsonValueKind.True && proof.PendingSubjectiveKind == ProofOutcomeKind.Subjective));

    // why the second half: a screen that only a program looked at never counts as seen by a person
    private static bool MatchesVisuals(JsonElement root, FixProof proof)
    {
        var said = ProofVisualRules.Read(root);
        return said.IsSuccess
            && said.Value.SequenceEqual((proof.VisualBaselines ?? []).Select(static v => v.Report()))
            && (!said.Value.Any(ProofVisualRules.NeedsEyes) || proof.PendingSubjectiveKind == ProofOutcomeKind.Subjective);
    }

    private static bool HasItsPictures(FixProof proof, IReadOnlyDictionary<(ProofSide Side, string Key), ReadOnlyMemory<byte>>? pictures) =>
        (proof.VisualBaselines ?? []).All(v => pictures?.TryGetValue((ProofSide.New, v.BaselineKey), out var png) == true
            ? string.Equals(Convert.ToHexStringLower(SHA256.HashData(png.Span)), v.AfterSha256, StringComparison.Ordinal)
            : v.AfterSha256 is null)
        && (pictures?.Keys.All(k => proof.VisualBaselines?.Any(v => v.BaselineKey == k.Key) == true) ?? true);

    private static bool MatchesOutcome(JsonElement element, ProofOutcome expected)
    {
        var parsed = AwJson.Deserialize<ProofOutcome>(Encoding.UTF8.GetBytes(element.GetRawText()), _json);
        return parsed.IsSuccess && parsed.Value == expected;
    }

    private static bool Field(JsonElement root, string name, string expected) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.ValueEquals(expected);
}
