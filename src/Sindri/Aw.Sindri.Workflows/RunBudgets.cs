using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>The token budget a run walks with.</summary>
/// <param name="source">The token budget of a run whose spec sets none (#3805); null sets no cap.</param>
/// <param name="frozen">Where the budget a run started with is kept (#4550), so the run page shows the cap the walk used; null keeps none.</param>
internal sealed class RunBudgets(IRunBudgetSource? source = null, IFrozenRunBudgets? frozen = null)
{
    // The run's budget: the one already kept for it (a retried load), else the spec's, else the profile's now; kept for the run page when it was not.
    // A store that fails fails the load, which Temporal retries: recomputing from today's profile after a failed read, or going on without a kept budget, would show the page a cap the walk did not use.
    internal async Task<long?> Of(WorkflowRunId run, GraphSpec spec, CancellationToken cancel)
    {
        if (frozen is not null && GraphFailures.Value(await frozen.Frozen(run, cancel).ConfigureAwait(false)) is { } earlier)
        {
            return earlier > 0 ? earlier : null;
        }

        var tokens = spec.Budget?.Tokens ?? (source is null ? null : await source.DefaultTokens(cancel).ConfigureAwait(false));
        if (frozen is not null)
        {
            _ = GraphFailures.Value(await frozen.Freeze(run, tokens, cancel).ConfigureAwait(false));
        }

        return tokens;
    }
}
