using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): the "Not tested yet. Activate anyway?" confirm on Activate (#3200, spec §5.3).</summary>
internal sealed partial class WorkflowsPageViewModel
{
    /// <summary>True while the untested-Activate confirm shows.</summary>
    public bool IsConfirmingActivate { get; private set => Set(ref field, value); }

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The confirm's sentence.</summary>
    public string ActivateConfirmText => Labels.WfActivateUntested;

    /// <summary>The yes button's words.</summary>
    public string ActivateAnywayText => Labels.WfActivateAnyway;

    /// <summary>The second button's words.</summary>
    public string TestFirstText => Labels.WfTestRunFirst;

    /// <summary>The cancel button's words.</summary>
    public string ActivateCancelText => Labels.WfActivateCancel;

    /// <summary>The keys line.</summary>
    public string ActivateKeysText => Labels.WfActivateKeys;
#pragma warning restore CA1822, MA0041

    /// <summary>Activate as the button does it: a revision with no passing test asks first, a tested one activates at once.</summary>
    /// <param name="cancellationToken">Cancels the call and the reads.</param>
    /// <returns>A task that completes when the confirm shows or the answer is.</returns>
    internal Task PressActivate(CancellationToken cancellationToken)
    {
        if (!(CanActivate || CanMakeLive))
        {
            return Task.CompletedTask;
        }

        if (Runs.NewestTested is not null)
        {
            return Activate(cancellationToken);   // a passing test, fenced or with the model: one press (spec §5.3)
        }

        IsConfirmingActivate = true;
        return Task.CompletedTask;
    }

    /// <summary>The confirm's "Activate anyway" (Enter): activates the newest revision with untestedOk.</summary>
    /// <param name="cancellationToken">Cancels the call and the reads.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task ConfirmActivateAnyway(CancellationToken cancellationToken)
    {
        IsConfirmingActivate = false;
        return ChangeState(CanActivate || CanMakeLive, UntestedActivateCall, Labels.WfActivateRefused, cancellationToken);
    }

    private async Task<Error?> UntestedActivateCall(Uri url, string slug, CancellationToken cancellationToken)
    {
        var activated = await Api.ActivateUntestedWorkflow(url, slug, cancellationToken).ConfigureAwait(true);
        return activated.IsError ? activated.Error : null;
    }

    /// <summary>The confirm's Cancel (Esc): closes it and sends nothing.</summary>
    internal void CancelActivateConfirm() => IsConfirmingActivate = false;

    /// <summary>The confirm's "Test run first": closes it and runs the fenced test.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the test's page is open or its refusal shows.</returns>
    internal Task TestFirst(CancellationToken cancellationToken)
    {
        IsConfirmingActivate = false;
        return TestRun(withModel: false, cancellationToken);
    }
}
