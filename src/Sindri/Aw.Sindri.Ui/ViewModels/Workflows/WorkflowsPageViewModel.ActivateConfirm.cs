using Aw.Kernel;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): the "Not tested yet. Activate anyway?" confirm on Activate (#3200, spec §5.3).</summary>
internal sealed partial class WorkflowsPageViewModel
{
    /// <summary>True while the untested-Activate confirm shows.</summary>
    public bool IsConfirmingActivate { get; private set => Set(ref field, value); }

    /// <summary>Activate as the button does it: a revision with no passing test asks first, a tested one activates at once.</summary>
    /// <param name="cancellationToken">Cancels the call and the reads.</param>
    /// <returns>A task that completes when the confirm shows or the answer is.</returns>
    internal Task PressActivate(CancellationToken cancellationToken) => Activate(cancellationToken);

    /// <summary>The confirm's "Activate anyway" (Enter): activates the newest revision with untestedOk.</summary>
    /// <param name="cancellationToken">Cancels the call and the reads.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task ConfirmActivateAnyway(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The confirm's Cancel (Esc): closes it and sends nothing.</summary>
    internal void CancelActivateConfirm()
    {
    }

    /// <summary>The confirm's "Test run first": closes it and runs the fenced test.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the test's page is open or its refusal shows.</returns>
    internal Task TestFirst(CancellationToken cancellationToken) => Task.CompletedTask;
}
