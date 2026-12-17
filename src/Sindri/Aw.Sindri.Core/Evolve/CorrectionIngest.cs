using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Core.Evolve;

/// <summary>
/// One correction pass: group a bounded page of outcomes, save each nomination through the proposal store, then move the cursor.
/// The cursor moves last, so a crash between the two replays the page, and the store's merge and rejection rules keep the replay harmless.
/// </summary>
[SuppressMessage("Meziantou.Analyzer", "MA0182:Internal type is apparently never used", Justification = "The evolution service calls it once plan position 04 lands; until then only the tests do.")]
internal sealed class CorrectionIngest(IProposalStore store, ICorrectionCursor cursor)
{
    /// <summary>The origin recorded on every proposal this pass saves.</summary>
    public const string Origin = "service:corrections";

    /// <summary>Runs one pass.</summary>
    /// <param name="page">The outcomes after the cursor, oldest first, already bounded by the reader.</param>
    /// <param name="cancellationToken">Cancels the pass.</param>
    /// <returns>What the pass did, or the first error; the cursor is unchanged on any error.</returns>
    public async ValueTask<Result<CorrectionIngested>> Run(IReadOnlyList<CorrectionOutcome> page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        var start = await cursor.Read(cancellationToken).ConfigureAwait(false);
        if (start.IsError)
        {
            return start.Error;
        }

        var candidates = CorrectionGroups.Group(page);
        var (nominated, rejected) = (0, 0);
        foreach (var candidate in candidates.Where(static c => c.Route == CorrectionRoute.Nominate))
        {
            var saved = await store.Save(Draft(candidate), cancellationToken).ConfigureAwait(false);
            if (saved.IsError)
            {
                return saved.Error;
            }

            if (saved.Value.Outcome == ProposalSaveOutcome.PreviouslyRejected)
            {
                rejected++;
            }
            else
            {
                nominated++;
            }
        }

        var next = page.Count == 0 ? start.Value : Math.Max(start.Value, page.Max(static o => o.Sequence));
        var moved = await cursor.Advance(next, cancellationToken).ConfigureAwait(false);
        return moved.IsError
            ? moved.Error
            : new CorrectionIngested(nominated, candidates.Count(static c => c.Route == CorrectionRoute.Inspect), rejected, next);
    }

    // why: only opaque refs and counts go in; the sessions are recorded by code from the refs, never from any text
    private static ProposalToSave Draft(CorrectionCandidate candidate)
    {
        var rationale = string.Create(CultureInfo.InvariantCulture, $"{candidate.Support} independent reviews confirmed this fix.");
        var proposal = new Proposal(KindOf(candidate.Target), candidate.Target, candidate.Title, rationale, new ProposalChange([], candidate.Title), candidate.SourceRefs);
        var sources = candidate.SourceRefs.Select(static r => r.Split('#')[0]).Distinct(StringComparer.Ordinal).Select(static s => new LeakSource(s, []));
        return new ProposalToSave(proposal, ProposalTiers.For(proposal).Tier, [.. sources], Origin);
    }

    private static ProposalKind KindOf(string target) =>
        target.StartsWith("skill:", StringComparison.Ordinal) ? ProposalKind.SkillEdit
        : target.StartsWith("rule:", StringComparison.Ordinal) ? ProposalKind.StyleRule
        : target.StartsWith("doc:", StringComparison.Ordinal) ? ProposalKind.Docs
        : ProposalKind.Code;
}
