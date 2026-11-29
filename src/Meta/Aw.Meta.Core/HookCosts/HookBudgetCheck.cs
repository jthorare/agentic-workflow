using Aw.Kernel;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Core.HookCosts;

/// <summary>
/// Judges each session's hook cost records against the budgets, off every hook's path: it runs when `aw-meta hook-costs` or
/// `aw-meta health` runs. It reads the sessions whose file changed since the last check and those with a budget still over,
/// keeps the result in state.json, writes one over flag per session and hook (never for a hook that must always run), and
/// returns one notice per budget that went over or came back. Nothing here skips or stops a hook.
/// </summary>
/// <param name="files">The session files.</param>
/// <param name="store">The budgets, the kept state and the flags.</param>
/// <param name="clock">Dates the check.</param>
public sealed class HookBudgetCheck(IHookCostFiles files, IHookBudgetStore store, TimeProvider clock)
{
    /// <summary>Runs one check.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What is over now and what changed, or an error when the files can't be listed or the state can't be kept.</returns>
    public ValueTask<Result<HookBudgetOutcome>> Run(CancellationToken cancellationToken) =>
        throw new NotSupportedException($"red: the budget check over {files} and {store} with {clock} is not built yet");
}
