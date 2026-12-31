using System.Collections.ObjectModel;
using System.Text;
using Aw.Kernel.Json;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The custom buttons of the review bar (#5525 R3): the viewer's own, kept with the UI preferences. A shell button sends its command and the PR's values to Sindri, which quotes each value into the
/// script and runs it; a workflow button starts the workflow with the values as its payload. The UI builds no shell text.
/// </summary>
internal sealed class ReviewActionsViewModel : ObservableObject
{
    private readonly ISindriApi _api;
    private readonly Preferences? _preferences;
    private ReviewActionTarget? _target;

    internal ReviewActionsViewModel(ISindriApi api, Preferences? preferences)
    {
        (_api, _preferences) = (api, preferences);
    }

    /// <summary>The buttons, in the order the viewer added them.</summary>
    public ObservableCollection<ReviewActionButtonViewModel> Buttons { get; } = [];

    /// <summary>True when the review bar shows custom buttons.</summary>
    public bool HasButtons => Buttons.Count > 0;

    /// <summary>True while the add form shows.</summary>
    public bool IsEditing { get; private set => Set(ref field, value); }

    /// <summary>The new button's label.</summary>
    public string NewLabel { get; set => Set(ref field, value ?? string.Empty); } = string.Empty;

    /// <summary>The new button's command or workflow slug.</summary>
    public string NewCommand { get; set => Set(ref field, value ?? string.Empty); } = string.Empty;

    /// <summary>True when the new button runs a workflow, false for a shell command.</summary>
    public bool NewIsWorkflow { get; set => Set(ref field, value); }

    /// <summary>What the last press did: "Checkout: done", the exit code, or Sindri's refusal; empty before any.</summary>
    public string Outcome { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The last lines the script printed.</summary>
    public string Output { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True while a button runs.</summary>
    public bool IsRunning
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanRun));
        }
    }

    /// <summary>True while the page shows no current head: the buttons send nothing.</summary>
    public bool IsHeld
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(CanRun));
        }
    }

    /// <summary>True when a button can be pressed.</summary>
    public bool CanRun => !IsHeld && !IsRunning;

    /// <summary>The page shows a PR: the buttons act on it.</summary>
    /// <param name="target">The PR.</param>
    internal void Bind(ReviewActionTarget target)
    {
        // why: the newer read of the same PR keeps what the last press said
        if (_target is not { } before || before.Number != target.Number || !string.Equals(before.Repo, target.Repo, StringComparison.Ordinal))
        {
            (Outcome, Output) = (string.Empty, string.Empty);
        }

        _target = target;
    }

    /// <summary>Reads the saved buttons.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the buttons show.</returns>
    internal async Task Load(CancellationToken cancellationToken)
    {
        if (_preferences is null)
        {
            return;
        }

        try
        {
            Show((await _preferences.Load(cancellationToken).ConfigureAwait(true)).ReviewsChat?.Actions ?? []);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // why: the buttons are a convenience; none show
        }
    }

    /// <summary>Opens or closes the add form.</summary>
    internal void ToggleEditing() => IsEditing = !IsEditing;

    /// <summary>Adds the typed button when it is valid, and keeps the list.</summary>
    /// <returns>True when a button was added.</returns>
    internal bool Add()
    {
        var action = new ReviewActionPref(NewLabel.Trim(), NewIsWorkflow ? ReviewActionPref.Workflow : ReviewActionPref.Shell, NewCommand.Trim());
        if (!action.IsValid || Buttons.Count >= ReviewChatPrefs.MaxActions)
        {
            Outcome = action.IsValid ? Labels.ReviewActionTooMany : Labels.ReviewActionInvalid;
            return false;
        }

        Buttons.Add(new ReviewActionButtonViewModel(action));
        (NewLabel, NewCommand) = (string.Empty, string.Empty);
        Save();
        return true;
    }

    /// <summary>Removes a button and keeps the list.</summary>
    /// <param name="button">The button.</param>
    internal void Remove(ReviewActionButtonViewModel button)
    {
        if (Buttons.Remove(button))
        {
            Save();
        }
    }

    /// <summary>A press: runs the button on the shown PR.</summary>
    /// <param name="button">The button.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>When the outcome shows.</returns>
    internal async Task Run(ReviewActionButtonViewModel button, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(button);
        if (_target is not { } target || !CanRun)
        {
            return;
        }

        (IsRunning, Outcome, Output) = (true, string.Empty, string.Empty);
        try
        {
            var action = button.Action;
            if (string.Equals(action.Kind, ReviewActionPref.Workflow, StringComparison.Ordinal))
            {
                await RunWorkflow(target, action, cancellationToken).ConfigureAwait(true);
            }
            else
            {
                await RunShell(target, action, cancellationToken).ConfigureAwait(true);
            }
        }
        finally
        {
            IsRunning = false;
        }
    }

    private async Task RunShell(ReviewActionTarget target, ReviewActionPref action, CancellationToken cancellationToken)
    {
        var answer = await _api.RunReviewAction(target.Api, target.Repo, target.Number, new ReviewActionSend(action.Command, target.Url, target.Head, target.Base), cancellationToken).ConfigureAwait(true);
        if (answer.IsError)
        {
            Outcome = Labels.ReviewActionRefused(action.Label, answer.Error.Message);
            return;
        }

        var ran = answer.Value;
        Outcome = ran.TimedOut ? Labels.ReviewActionTimedOut(action.Label) : ran.Ran && ran.ExitCode == 0 ? Labels.ReviewActionOk(action.Label) : Labels.ReviewActionFailed(action.Label, ran.ExitCode);
        Output = ran.Output.TrimEnd();
    }

    private async Task RunWorkflow(ReviewActionTarget target, ReviewActionPref action, CancellationToken cancellationToken)
    {
        var payload = Encoding.UTF8.GetString(AwJson.Serialize(new ReviewActionWorkflowPayload(target.Url, target.Number, target.Repo, target.Head, target.Base), SindriApiClient.Json));
        var started = await _api.StartWorkflowRun(target.Api, action.Command, payload, cancellationToken).ConfigureAwait(true);
        Outcome = started.IsError ? Labels.ReviewActionRefused(action.Label, started.Error.Message) : Labels.ReviewActionStarted(action.Label);
    }

    private void Show(IReadOnlyList<ReviewActionPref> actions)
    {
        Buttons.Clear();
        foreach (var action in actions)
        {
            Buttons.Add(new ReviewActionButtonViewModel(action));
        }

        OnChanged(nameof(HasButtons));
    }

    private void Save()
    {
        var actions = Buttons.Select(static b => b.Action).ToList();
        OnChanged(nameof(HasButtons));
        _ = _preferences?.Update(p => p with { ReviewsChat = (p.ReviewsChat ?? new ReviewChatPrefs()) with { Actions = actions } });
    }
}
