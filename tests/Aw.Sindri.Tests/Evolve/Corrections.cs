using System.Globalization;
using Aw.Sindri.Core.Evolve;

namespace Aw.Sindri.Tests.Evolve;

/// <summary>Synthetic review outcomes for the correction tests: made-up repo ids, shas and refs, no real text.</summary>
internal static class Corrections
{
    public const string Target = "skill:review";
    public const string Title = "Run the tests before saying done";

    public static CorrectionOutcome Fix(long sequence, string lineage, string finding = "f1", string headSha = "aaaa0001", string mergeBase = "bbbb0001", string provider = "claude-code") =>
        Of(sequence, CorrectionDisposition.ConfirmedFix, lineage, finding, headSha, mergeBase, provider);

    public static CorrectionOutcome Of(
        long sequence,
        CorrectionDisposition disposition,
        string lineage,
        string finding = "f1",
        string headSha = "aaaa0001",
        string mergeBase = "bbbb0001",
        string provider = "claude-code",
        string title = Title) =>
        new(sequence, new CorrectionObservation(1001, 40 + (int)sequence, headSha, mergeBase, $"diff-{lineage}-{headSha}", finding), disposition, lineage, Target, title, provider,
            string.Create(CultureInfo.InvariantCulture, $"transcript:{lineage}0000#{sequence}"));
}
