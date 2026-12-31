using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Bounds on the comparisons copied into a proof and the board ledger.</summary>
public static class ProofOutcomeRules
{
    /// <summary>Checks every field before storage. Legacy checks can have no comparisons.</summary>
    public static bool Valid(IReadOnlyList<ProofOutcome>? outcomes) => outcomes is { Count: <= 8 } && outcomes.All(Valid);

    private static bool Valid(ProofOutcome? value) => value is not null
        && Enum.IsDefined(value.Kind) && Enum.IsDefined(value.Shape)
        && Line(value.Headline, 140) && Line(value.Metric, 64) && Line(value.Before, 40) && Line(value.After, 40)
        && Details(value);

    private static bool Details(ProofOutcome value) =>
        ((value.Shape == ProofOutcomeShape.Invariant && value.Delta is { Length: 0 }) || Line(value.Delta, 32))
        && (value.Unit is null || Line(value.Unit, 16)) && Reference(value.EvidenceRef);

    private static bool Line(string? text, int cap) => !string.IsNullOrWhiteSpace(text) && text.Length <= cap
        && !text.Any(static ch => char.IsControl(ch) || ch is '\u2028' or '\u2029');

    private static bool Reference(string path) => Line(path, 300) && !path.AsSpan().ContainsAny(':', '\\', '~')
        && !path.Contains('%', StringComparison.Ordinal)
        && path.Split('/').All(static part => ValidPart(part.Trim()));

    private static bool ValidPart(string part) => part.Length > 0 && !string.Equals(part, ".", StringComparison.Ordinal)
        && !string.Equals(part, "..", StringComparison.Ordinal);

    /// <summary>Scrubs each string separately before it reaches either store.</summary>
    public static FixProof Scrub(FixProof proof, ITextScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(proof);
        ArgumentNullException.ThrowIfNull(scrubber);
        return proof with
        {
            Outcomes = [.. proof.Outcomes.Select(o => o with
            {
                Headline = scrubber.Scrub(o.Headline),
                Metric = scrubber.Scrub(o.Metric),
                Before = scrubber.Scrub(o.Before),
                After = scrubber.Scrub(o.After),
                Delta = scrubber.Scrub(o.Delta),
                Unit = o.Unit is null ? null : scrubber.Scrub(o.Unit),
                EvidenceRef = scrubber.Scrub(o.EvidenceRef),
            })],
        };
    }
}
