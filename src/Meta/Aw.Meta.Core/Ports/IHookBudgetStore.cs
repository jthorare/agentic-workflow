using Aw.Kernel;

namespace Aw.Meta.Core.Ports;

/// <summary>Where the hook budgets come from and where the budget check keeps what it found: state.json and the over flags under $AW_STATE_DIR/meta/hook-costs/.</summary>
public interface IHookBudgetStore
{
    /// <summary>Reads the budget sources.</summary>
    /// <param name="variables">The environment variables to look up.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The sources; a file that is missing or can't be read is null.</returns>
    public ValueTask<Result<HookBudgetSources>> Sources(IReadOnlyList<string> variables, CancellationToken cancellationToken);

    /// <summary>Reads the kept state.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The text of state.json, or null when nothing was kept yet.</returns>
    public ValueTask<Result<string?>> State(CancellationToken cancellationToken);

    /// <summary>Keeps the state and makes the flag files exactly <paramref name="flags"/>: a flag not listed is removed. Of two flags with one file name (&lt;session&gt;.&lt;hook&gt;) the first is kept.</summary>
    /// <param name="state">The text of state.json.</param>
    /// <param name="flags">Every flag that should exist.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Nothing, or an error when a file can't be written.</returns>
    public ValueTask<Result<Unit>> Save(string state, IReadOnlyList<HookOverFlag> flags, CancellationToken cancellationToken);
}
