using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Core.Ports;

/// <summary>Evaluates opt-in session budget skips for advisory hooks.</summary>
public interface IHookBudgetGate
{
    /// <summary>
    /// Returns true when the advisory hook is over budget with 'enforce skip' for this session.
    /// On true, also records the skipped cost entry and a 'budget-skip' fail-open row.
    /// </summary>
    /// <param name="check">Budget check parameters.</param>
    /// <returns>True when the caller must skip executing the hook.</returns>
    public bool ShouldSkip(HookBudgetCheck check);
}
