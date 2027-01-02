using System.Globalization;
using System.Text;
using Aw.Sindri.Contracts.Http;
using Aw.Sindri.Contracts.Setup.Http;
using Aw.Sindri.Contracts.Workflows.Http;
using SetupState = Aw.Sindri.Contracts.Http.SetupState;

namespace Aw.Sindri.Host.Commands;

/// <summary>The setup list as 'sindri setup' prints it: one line per step with its plain title, its state and what is true now, then how many are done.</summary>
internal static class SetupText
{
    internal static string Render(Features.GetSetup.GetSetupResponse setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        return Render([.. setup.Steps.Select(static step => new SetupStep(
            (SetupStepId)step.Id, step.Title, (SetupState)step.State, step.Why, step.Detail, Error: null, Action: null,
            step.Progress is { } progress ? new SetupProgress(progress.Done, progress.Total, progress.Unit) : null))]);
    }

    internal static string Render(GetSetupResponse setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        return Render(setup.Steps);
    }

    private static string Render(IReadOnlyList<SetupStep> steps)
    {
        var text = new StringBuilder();
        foreach (var step in steps)
        {
            _ = text.Append(State(step.State).PadRight(9)).Append(' ').Append(step.Title).Append(": ").Append(Say(step));
            if (step.Progress is { } progress && step.State != SetupState.Done)
            {
                _ = text.Append(string.Create(CultureInfo.InvariantCulture, $" ({progress.Done} of {progress.Total})"));
            }

            _ = text.Append('\n');
        }

        var done = steps.Count(static s => s.State is SetupState.Done or SetupState.Skipped);
        return text.Append(string.Create(CultureInfo.InvariantCulture, $"{done} of {steps.Count} steps done.\n")).ToString();
    }

    // A finished step says what it did; one that is open says why; a skipped one says why and what to do about it.
    private static string Say(SetupStep step) => step.State switch
    {
        SetupState.Done => step.Detail ?? step.Why,
        SetupState.Skipped => step.Detail is null ? step.Why : step.Why + " " + step.Detail,
        SetupState.Todo or SetupState.Running or SetupState.Failed or SetupState.NeedsYou => step.Why,
        _ => throw new ArgumentOutOfRangeException(nameof(step), step.State, "Not a setup state"),
    };

    /// <summary>The state as the API writes it.</summary>
    internal static string State(SetupState state) => state switch
    {
        SetupState.Todo => "todo",
        SetupState.Running => "running",
        SetupState.Done => "done",
        SetupState.Failed => "failed",
        SetupState.NeedsYou => "needs-you",
        SetupState.Skipped => "skipped",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Not a setup state"),
    };
}
