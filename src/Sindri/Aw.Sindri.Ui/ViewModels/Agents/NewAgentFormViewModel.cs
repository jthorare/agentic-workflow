using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>
/// The New agent form (agents spec §15.4, U8): a sheet that starts a one-off agent. Ctrl+Enter starts and closes it on a 2xx; Ctrl+Shift+Enter
/// starts and keeps it open for the next one; Esc closes it and keeps what was typed; an error shows in the form and keeps the prompt and the actId.
/// </summary>
#pragma warning disable MA0182 // why: the Agents page wires the form with its view (DG2)
internal sealed partial class NewAgentFormViewModel : ObservableObject
{
    private static readonly string[] _derived =
    [
        nameof(IsStarting), nameof(CanStart), nameof(StartText), nameof(StatusText), nameof(RepoNote), nameof(RepoError), nameof(AgentError),
        nameof(SignInCommand), nameof(PromptError), nameof(PromptCount), nameof(HasSignInCommand), nameof(HasRepoNote), nameof(HasRepoError), nameof(HasAgentError), nameof(HasPromptError), nameof(HasFootError), nameof(HasFootLine), nameof(FootError), nameof(CanRetry), nameof(FootLine),
    ];

    private readonly Func<Uri?> _url;
    private readonly INewAgentRoute _route;
    private readonly IClipboard _clipboard;
    private readonly Func<string> _newActId;
    private bool _lastBackground;
    private bool _defaultsTaken;
    private bool _agentPicked;
    private bool _applyingDefault;
    private bool _serverPromptRefusal;
    private AgentStartedViewRef? _lastStarted;

    internal NewAgentFormViewModel(
        Func<Uri?> url, INewAgentRoute route, IClipboard clipboard, IReadOnlyList<RepoChoice> repos, NewAgentDefaults defaults,
        Func<string> newActId, ISindriApi api)
    {
        ArgumentNullException.ThrowIfNull(repos);
        ArgumentNullException.ThrowIfNull(defaults);
        (_url, _route, _clipboard, _newActId) = (url, route, clipboard, newActId);
        Picker = new ModelPickerViewModel(api, url, PickAgent, new ModelPickerOptions(PickModel: true, Only: [.. AgentChoice.All.Select(static a => a.Id)]));
        Repos = repos;
        _applyingDefault = true;   // the defaults below are not the person's pick
        Repo = repos.FirstOrDefault(r => string.Equals(r.Name, defaults.Repo, StringComparison.Ordinal)) ?? (repos.Count > 0 ? repos[0] : null);
        Agent = AgentChoice.All.FirstOrDefault(a => string.Equals(a.Id, defaults.Agent, StringComparison.Ordinal)) ?? AgentChoice.ClaudeCode;
        _applyingDefault = false;
        ActId = newActId();
    }

    /// <summary>The fields in Tab order.</summary>
    internal static IReadOnlyList<NewAgentField> FocusOrder { get; } = [NewAgentField.Prompt, NewAgentField.Repo, NewAgentField.Agent, NewAgentField.Worktree, NewAgentField.Start];

    /// <summary>Raised when the page should open a session's terminal view.</summary>
    internal event EventHandler<AgentOpenRequestedEventArgs>? OpenRequested;

    /// <summary>Raised when focus should move to a field.</summary>
    internal event EventHandler<NewAgentFocusEventArgs>? FocusRequested;

    /// <summary>True while the sheet is shown.</summary>
    public bool IsOpen { get; private set => Set(ref field, value); }

    /// <summary>The field with focus.</summary>
    public NewAgentField Focused { get; private set => Set(ref field, value); }

    /// <summary>The prompt as typed. Typing clears a refusal under it.</summary>
    public string Prompt
    {
        get;
        set
        {
            Set(ref field, value);
            _serverPromptRefusal = false;
            Changed();
        }
    } = string.Empty;

    /// <summary>The repos to choose from.</summary>
    public IReadOnlyList<RepoChoice> Repos { get; private set => Set(ref field, value); } = [];

    /// <summary>Takes the profile's repos and the last choices once they are read; what was typed or chosen already stays.</summary>
    /// <param name="repos">The repos.</param>
    /// <param name="defaults">The last start's repo and agent.</param>
    internal void SetRepos(IReadOnlyList<RepoChoice> repos, NewAgentDefaults defaults)
    {
        ArgumentNullException.ThrowIfNull(repos);
        ArgumentNullException.ThrowIfNull(defaults);
        var pickedName = Repo?.Name;   // before Repos changes: a ComboBox may write null into Repo when its items are swapped
        Repos = repos;
        _applyingDefault = true;
        Repo = repos.FirstOrDefault(r => string.Equals(r.Name, pickedName, StringComparison.Ordinal))
            ?? repos.FirstOrDefault(r => string.Equals(r.Name, defaults.Repo, StringComparison.Ordinal))
            ?? (repos.Count > 0 ? repos[0] : null);
        if (!_defaultsTaken)
        {
            _defaultsTaken = true;
            if (!_agentPicked)
            {
                Agent = AgentChoice.All.FirstOrDefault(a => string.Equals(a.Id, defaults.Agent, StringComparison.Ordinal)) ?? Agent;
            }
        }

        _applyingDefault = false;
    }

    /// <summary>The chosen repo; null when the profile has none. Choosing clears the error under it.</summary>
    public RepoChoice? Repo
    {
        get;
        set
        {
            var changed = !string.Equals(field?.Name, value?.Name, StringComparison.Ordinal);
            Set(ref field, value);
            if (changed)
            {
                RepoError = string.Empty;
            }

            Changed();
        }
    }

    /// <summary>The chosen agent. Choosing clears the error under it.</summary>
    public AgentChoice Agent
    {
        get;
        set
        {
            if (value is null)
            {
                return;   // a binding may write null (on unload): the agent stays
            }

            var before = field;
            var changed = !string.Equals(before?.Id, value.Id, StringComparison.Ordinal);
            Set(ref field, value);
            if (changed)
            {
                (AgentError, SignInCommand) = (string.Empty, string.Empty);
                _agentPicked |= !_applyingDefault;
                Model = null;   // a model belongs to one agent
            }

            ShowAgent();
            Changed();
        }
    }

    /// <summary>The chosen model; null for the agent's default.</summary>
    public string? Model { get; private set => Set(ref field, value); }

    /// <summary>The button that names the agent and model, and the list to pick others from (issue 5696).</summary>
    public ModelPickerViewModel Picker { get; }

    private void ShowAgent() => Picker.Show(new ModelPickerPlace("new-agent", Agent.Id, Model));

    private Task<bool> PickAgent(ModelPickerSelection selection, CancellationToken cancellationToken)
    {
        if (AgentChoice.All.FirstOrDefault(a => string.Equals(a.Id, selection.Agent, StringComparison.Ordinal)) is not { } agent)
        {
            return Task.FromResult(false);
        }

        Agent = agent;
        Model = selection.Model;
        _agentPicked = true;   // also when only the model changed: the last start's agent must not replace it
        AgentError = string.Empty;
        ShowAgent();
        Changed();
        return Task.FromResult(true);
    }

    /// <summary>True to make a one-off worktree first.</summary>
    public bool NewWorktree { get; set => Set(ref field, value); }

    /// <summary>True while a start is on its way; the fields are locked.</summary>
    public bool IsStarting { get; private set; }

    /// <summary>True when Start can be pressed.</summary>
    public bool CanStart => IsOpen && !IsStarting && Repo is not null && Prompt.Length <= Labels.NewAgentPromptLimit;

    /// <summary>The Start button's words.</summary>
    public string StartText => IsStarting ? Labels.NewAgentStarting : Labels.NewAgentStart;

    /// <summary>"Making the worktree" while a start with the switch on runs; else empty.</summary>
    public string StatusText => IsStarting && NewWorktree ? Labels.NewAgentMakingWorktree : string.Empty;

    /// <summary>"not onboarded" when the chosen repo is not; else empty.</summary>
    public string RepoNote => Repo is { Onboarded: false } ? Labels.NewAgentNotOnboarded : string.Empty;

    /// <summary>The prompt's counter: "37 / 8,000".</summary>
    public string PromptCount => Labels.NewAgentCount(Prompt.Length);

    /// <summary>True when the Agent error has a sign-in command to copy.</summary>
    public bool HasSignInCommand => SignInCommand.Length > 0;

    /// <summary>True when the chosen repo is not onboarded.</summary>
    public bool HasRepoNote => RepoNote.Length > 0;

    /// <summary>True when an error shows under Repo.</summary>
    public bool HasRepoError => RepoError.Length > 0;

    /// <summary>True when an error shows under Agent.</summary>
    public bool HasAgentError => AgentError.Length > 0;

    /// <summary>True when an error shows under Prompt.</summary>
    public bool HasPromptError => PromptError.Length > 0;

    /// <summary>True when an error shows at the foot.</summary>
    public bool HasFootError => FootError.Length > 0;

    /// <summary>True when the background-start line shows.</summary>
    public bool HasFootLine => FootLine.Length > 0;

    /// <summary>The error under Repo.</summary>
    public string RepoError { get; private set; } = string.Empty;

    /// <summary>The error under Agent.</summary>
    public string AgentError { get; private set; } = string.Empty;

    /// <summary>The sign-in command the Agent error carries; empty for none (no Copy command button).</summary>
    public string SignInCommand { get; private set; } = string.Empty;

    /// <summary>The error under Prompt: live over the limit, or after the server refused the length.</summary>
    public string PromptError => Prompt.Length > Labels.NewAgentPromptLimit || _serverPromptRefusal ? Labels.NewAgentPromptTooLong(Prompt.Length) : string.Empty;

    /// <summary>The error at the foot of the form.</summary>
    public string FootError { get; private set; } = string.Empty;

    /// <summary>True when the foot error has a Retry button.</summary>
    public bool CanRetry => FootError.Length > 0;

    /// <summary>The line after a background start: "Started claude in sindri."; empty for none.</summary>
    public string FootLine { get; private set; } = string.Empty;


    /// <summary>The idempotency key the next start sends; kept until a 2xx.</summary>
    internal string ActId { get; private set; }

    /// <summary>Shows the sheet with focus on Prompt, keeping what was typed.</summary>
    internal void Open()
    {
        IsOpen = true;   // an error of a finished start stays until the person changes a field or starts again
        Focus(NewAgentField.Prompt);
        Changed();
    }

    /// <summary>Closes the sheet and keeps what was typed.</summary>
    internal void Close()
    {
        if (IsStarting)
        {
            return;   // a start is on its way: its answer lands in this form, so Esc waits (the button reads Starting...)
        }

        IsOpen = false;
        Changed();
    }

    /// <summary>Moves focus to the next field (or the previous), wrapping.</summary>
    /// <param name="back">True for Shift+Tab.</param>
    internal void MoveFocus(bool back)
    {
        var at = FocusOrder.ToList().IndexOf(Focused);
        var next = (at + (back ? FocusOrder.Count - 1 : 1)) % FocusOrder.Count;
        Focus(FocusOrder[next]);
    }

    /// <summary>One key on the form; works from any field.</summary>
    /// <param name="key">Enter, Escape or Tab.</param>
    /// <param name="ctrl">Ctrl held.</param>
    /// <param name="shift">Shift held.</param>
    /// <param name="cancellationToken">Cancels a start.</param>
    /// <returns>True when the key was used.</returns>
    internal async Task<bool> Press(string key, bool ctrl, bool shift, CancellationToken cancellationToken)
    {
        if (!IsOpen)
        {
            return false;
        }

        switch (key)
        {
            case "Escape":
                Close();
                return true;
            case "Tab":
                MoveFocus(back: shift);
                return true;
            case "Enter" when ctrl:
                await Start(background: shift, cancellationToken).ConfigureAwait(true);
                return true;
            default:
                return false;
        }
    }
}
