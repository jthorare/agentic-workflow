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
    private const int PackLimit = 512 * 1024;

    // The runner owns proofs/staging/<run>/pack.json. No caller-supplied path is opened.
    private async ValueTask<Result<Unit>> ValidatePack(FixProof proof, CancellationToken cancellationToken)
    {
        if (!proof.Outcomes.Any(static o => o.Kind == ProofOutcomeKind.Objective))
        {
            return SindriErrors.ProofOutcomeMissing.With("Missing objective evidence (fix: emit at least one objective before->after or invariant ProofOutcome)");
        }

        var mismatch = SindriErrors.ProofHeadMismatch.With("Pack, runner or head mismatch (fix: re-run proof on live PR HEAD)");
        if (!ValidPackRow(proof) || proof.Provenance is not { } provenance)
        {
            return mismatch;
        }

        var path = home.Path;
        foreach (var part in new[] { "proofs", "staging", provenance["sindri:".Length..], "pack.json" })
        {
            path = Path.Combine(path, part);
            if (!Path.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            {
                return mismatch;
            }
        }

        var stream = File.OpenRead(path);
        await using var lifetime = stream.ConfigureAwait(false);
        if (stream.Length is <= 0 or > PackLimit)
        {
            return mismatch;
        }

        var bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        var digest = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));
        return string.Equals(proof.PackDigest, digest, StringComparison.Ordinal) && MatchesPack(bytes, proof) ? Unit.Value : mismatch;
    }

    private static bool ValidPackRow(FixProof proof) =>
        proof.Kind == ProofKind.VerificationPack && proof.Verdict == ProofVerdict.Fixed
        && proof.Outcomes.Any(static o => o.Kind == ProofOutcomeKind.Objective)
        && proof.NewCommit is { Length: 40 } && proof.NewCommit.All(char.IsAsciiHexDigit)
        && ValidSource(proof.PackDigest, proof.Provenance);

    private static bool ValidSource(string? packDigest, string? provenance) =>
        packDigest is { Length: 71 } digest && digest.StartsWith("sha256:", StringComparison.Ordinal)
        && digest[7..].All(char.IsAsciiHexDigitLower)
        && provenance is { Length: > 7 and <= 128 } source && source.StartsWith("sindri:", StringComparison.Ordinal)
        && source[7..].All(static ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_');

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
        && (!root.TryGetProperty("needs_subjective", out var needs) || needs.ValueKind == JsonValueKind.False
            || (needs.ValueKind == JsonValueKind.True && proof.PendingSubjectiveKind == ProofOutcomeKind.Subjective));

    private static bool MatchesOutcome(JsonElement element, ProofOutcome expected)
    {
        var parsed = AwJson.Deserialize<ProofOutcome>(Encoding.UTF8.GetBytes(element.GetRawText()), _json);
        return parsed.IsSuccess && parsed.Value == expected;
    }

    private static bool Field(JsonElement root, string name, string expected) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.ValueEquals(expected);
}
