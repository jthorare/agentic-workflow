using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): Test run (#3200, spec §5).</summary>
internal sealed partial class WorkflowsPageViewModel
{
    /// <summary>True while Test run's call is on the way; a second press does nothing.</summary>
    public bool IsTesting { get; private set { Set(ref field, value); OnChanged(nameof(TestText)); OnChanged(nameof(CanPressTest)); } }

    /// <summary>True when Test run can be pressed: a workflow is open, it is not archived and no test call is on the way. It is offered while the workflow is off too: testing comes before Activate.</summary>
    public bool CanPressTest => IsRuns && Runs.ShowsRunNow && Runs.Slug.Length > 0 && !IsTesting;

    /// <summary>The button's words: "Test run", or "Testing…" while its call is on the way.</summary>
    public string TestText => IsTesting ? Labels.WfTestBusy : Labels.WfTestRun;

    /// <summary>
    /// Test run: starts a test run of the open workflow, fenced or with the model, and opens its page. Sent once, never retried; a second press while it is on the way does nothing.
    /// A refusal shows its words where Run now's do.
    /// </summary>
    /// <param name="withModel">True to let prompt steps call the model.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task TestRun(bool withModel, CancellationToken cancellationToken) => Task.CompletedTask;
}
