using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The tested fact of the open workflow's newest revision (<see cref="RunsViewModel"/>, continued; #3200).</summary>
internal sealed partial class RunsViewModel
{
    /// <summary>The newest revision's passing test run, or null: untested, its newest test failed, or a Sindri that serves none. Activate turns the newest revision on, so this is the fact it asks about.</summary>
    internal WorkflowTested? NewestTested { get; private set { Set(ref field, value); OnChanged(nameof(TestedText)); } }

    /// <summary>The header's tested fact: "Passed (Fenced)", "Passed (With model)" or "Not tested"; empty until the workflow is read.</summary>
    public string TestedText => Shown is null ? string.Empty : NewestTested is { } tested ? Labels.WfTestedFact(tested.Mode) : Labels.WfNotTested;

    // the last good read of the newest revision (or of the live one when no newer revision exists) says it; a failed read keeps the old fact
    private void KeepTested(Result<WorkflowView> drawn) => NewestTested = drawn.IsSuccess ? drawn.Value.Tested : NewestTested;
}
