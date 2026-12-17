using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Core.Evolve;

/// <summary>
/// One correction pass: read the outcomes after the cursor, regroup each correction they touch over its whole private history, save each nomination through the proposal store, then move the cursor.
/// The cursor moves last, so a crash between the two replays the page, and the store's merge and rejection rules keep the replay harmless.
/// </summary>
[SuppressMessage("Meziantou.Analyzer", "MA0182:Internal type is apparently never used", Justification = "The evolution service calls it once plan position 04 lands; until then only the tests do.")]
internal sealed class CorrectionIngest(IProposalStore store, ICorrectionCursor cursor, ICorrectionLog log)
{
    /// <summary>The origin recorded on every proposal this pass saves.</summary>
    public const string Origin = "service:corrections";

    /// <summary>The most outcomes one pass reads after the cursor.</summary>
    public const int PageSize = 200;

    /// <summary>Runs one pass: the page after the cursor, regrouped with every earlier outcome of the corrections it touches.</summary>
    /// <param name="cancellationToken">Cancels the pass.</param>
    /// <returns>What the pass did, or the first error; the cursor is unchanged on any error.</returns>
    public async ValueTask<Result<CorrectionIngested>> Run(CancellationToken cancellationToken)
    {
        var start = await cursor.Read(cancellationToken).ConfigureAwait(false);
        if (start.IsError)
        {
            return start.Error;
        }

        var window = await Window(start.Value, cancellationToken).ConfigureAwait(false);
        if (window.IsError)
        {
            return window.Error;
        }

        if (window.Value is not { } read)
        {
            return new CorrectionIngested(0, 0, 0, 0, 0, start.Value);
        }

        var candidates = CorrectionGroups.Group(read.Outcomes);
        var saved = await SaveAll(candidates, cancellationToken).ConfigureAwait(false);
        if (saved.IsError)
        {
            return saved.Error;
        }

        var moved = await cursor.Advance(read.Next, cancellationToken).ConfigureAwait(false);
        var (nominated, merged, rejected, contested) = saved.Value;
        return moved.IsError
            ? moved.Error
            : new CorrectionIngested(nominated, merged, candidates.Count(static c => c.Route == CorrectionRoute.Inspect), contested, rejected, read.Next);
    }

    // why: support counts across passes, so a fix on Monday and another on Thursday nominate on Thursday; null when nothing is new
    private async ValueTask<Result<(IReadOnlyList<CorrectionOutcome> Outcomes, long Next)?>> Window(long start, CancellationToken cancellationToken)
    {
        var page = await log.After(start, PageSize, cancellationToken).ConfigureAwait(false);
        if (page.IsError || page.Value.Count == 0)
        {
            return page.IsError ? page.Error : Results.Success<(IReadOnlyList<CorrectionOutcome>, long)?>(value: null);
        }

        var next = page.Value.Max(static o => o.Sequence);
        var keys = page.Value.Select(static o => (o.Target, Title: ProposalTitles.Normalized(o.Title))).Distinct().ToList();
        var history = await log.For(keys, next, cancellationToken).ConfigureAwait(false);
        return history.IsError ? history.Error : Results.Success<(IReadOnlyList<CorrectionOutcome>, long)?>(([.. history.Value.Concat(page.Value)], next));
    }

    // why: a nomination is saved; a contradicted correction parks any live proposal it already has, so it can never be staged on stale support
    private async ValueTask<Result<(int Nominated, int Merged, int Rejected, int Contested)>> SaveAll(IReadOnlyList<CorrectionCandidate> candidates, CancellationToken cancellationToken)
    {
        var contested = 0;
        foreach (var candidate in candidates.Where(static c => c.Route == CorrectionRoute.Inspect))
        {
            var held = await store.Hold(candidate.Target, candidate.Title, cancellationToken).ConfigureAwait(false);
            if (held.IsError)
            {
                return held.Error;
            }

            contested += held.Value is null ? 0 : 1;
        }

        var outcomes = new List<ProposalSaveOutcome>();
        foreach (var candidate in candidates.Where(static c => c.Route == CorrectionRoute.Nominate))
        {
            var saved = await store.Save(Draft(candidate), cancellationToken).ConfigureAwait(false);
            if (saved.IsError)
            {
                return saved.Error;
            }

            outcomes.Add(saved.Value.Outcome);
        }

        return (outcomes.Count(static o => o == ProposalSaveOutcome.Saved), outcomes.Count(static o => o == ProposalSaveOutcome.Merged),
            outcomes.Count(static o => o == ProposalSaveOutcome.PreviouslyRejected), contested);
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
