using Aw.Kernel;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Core.HookCosts;

/// <summary>
/// Judges each session's hook cost records against the budgets, off every hook's path: it runs when `aw-meta hook-costs` or
/// `aw-meta health` runs. Until the budgets are read it finds nothing over.
/// </summary>
public sealed class HookBudgetCheck
{
    private readonly IHookCostFiles _files;

    /// <summary>Makes the check.</summary>
    /// <param name="files">The session files.</param>
    /// <param name="store">The budgets, the kept state and the flags.</param>
    /// <param name="clock">Dates the check.</param>
    public HookBudgetCheck(IHookCostFiles files, IHookBudgetStore store, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(clock);
        _files = files;
    }

    /// <summary>Runs one check.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What is over now and what changed, or an error when the files can't be listed or the state can't be kept.</returns>
    public async ValueTask<Result<HookBudgetOutcome>> Run(CancellationToken cancellationToken)
    {
        var listed = await _files.List(cancellationToken).ConfigureAwait(false);
        return listed.IsError ? listed.Error : new HookBudgetOutcome([], []);
    }
}
