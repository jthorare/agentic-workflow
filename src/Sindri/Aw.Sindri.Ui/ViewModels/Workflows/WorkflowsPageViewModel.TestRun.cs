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

    /// <summary>The arrow's accessible name.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string TestMenuText => Labels.WfTestMenu;

    /// <summary>The menu's fenced item: its words and what it does, one line.</summary>
    public string TestFencedItemText => Labels.WfTestRun + " · " + Labels.WfTestFencedNote;

    /// <summary>The menu's with-model item: its words and what it does, one line.</summary>
    public string TestModelItemText => Labels.WfTestWithModel + " · " + Labels.WfTestModelNote;
#pragma warning restore CA1822, MA0041

    /// <summary>
    /// Test run: starts a test run of the open workflow, fenced or with the model, and opens its page. Sent once, never retried; a second press while it is on the way does nothing.
    /// A refusal shows its words where Run now's do.
    /// </summary>
    /// <param name="withModel">True to let prompt steps call the model.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task TestRun(bool withModel, CancellationToken cancellationToken)
    {
        if (_url is not { } url || !CanPressTest)
        {
            return;
        }

        var slug = Runs.Slug;
        IsTesting = true;
        Runs.Note(string.Empty);
        try
        {
            var started = await Api.TestWorkflow(url, slug, withModel, cancellationToken).ConfigureAwait(true);
            if (!string.Equals(Runs.Slug, slug, StringComparison.Ordinal))
            {
                return;   // the page moved to another workflow meanwhile: its note is not this answer's
            }

            if (started.IsError)
            {
                var unsure = string.Equals(started.Error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal);
                Runs.Note(unsure ? Labels.WfTestUnsure(started.Error) : Labels.WfTestRefused(started.Error));
                return;
            }

            Run.ExpectStarting(started.Value.Run);   // the views row may come after the reply
            await OpenRun(started.Value.Run, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            IsTesting = false;
        }
    }
}
