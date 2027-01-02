using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Memory;

namespace Aw.Sindri.Core.Views;

/// <summary>
/// Enforces the owner/workflow-only mutation policy for <see cref="ReservedMemoryNames.EmpiricalResearch"/> and any memory configured
/// in a board column rule's <see cref="BoardBindingRow.MemoryNames"/>. Shared by write and forget slices so untrusted agent sessions
/// cannot poison or erase column or cooldown memories (ARCH-SLICE-001).
/// </summary>
public static class ColumnMemoryPolicy
{
    /// <summary>Checks whether the current caller may write or forget facts in <paramref name="name"/>.</summary>
    /// <param name="callers">The caller context accessor.</param>
    /// <param name="name">The target memory name.</param>
    /// <param name="views">The view reader used to inspect column-configured memory bindings.</param>
    /// <param name="cancellationToken">Cancels the view read.</param>
    /// <returns>An authorization or read error when mutation is refused; null when allowed.</returns>
    public static async ValueTask<Error?> Refusal(
        ICallerContextAccessor callers,
        MemoryName name,
        IBoardViewReader views,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(callers);
        ArgumentNullException.ThrowIfNull(views);
        if (ReservedMemoryNames.Refusal(callers, name) is { } reserved)
        {
            return reserved;
        }

        if (ReservedMemoryNames.IsOwnerOrWorkflow(callers.Current))
        {
            return null;
        }

        if (ReservedMemoryNames.IsWorkflowOwned(name))
        {
            return ReservedMemoryNames.WorkflowOwnedRefusal(callers, name);
        }

        var bindings = await views.List<BoardBindingRow>(ViewNames.BoardBindings, cancellationToken).ConfigureAwait(false);
        if (bindings.IsError)
        {
            return bindings.Error;
        }

        return IsColumnConfigured(bindings.Value, name)
            ? ReservedMemoryNames.WorkflowOwnedRefusal(callers, name)
            : null;
    }

    private static bool IsColumnConfigured(IReadOnlyList<BoardBindingRow> bindings, MemoryName name) =>
        bindings.Any(b => b.MemoryNames is { Count: > 0 } names && names.Contains(name.Value, StringComparer.Ordinal));
}
