using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Controls;

/// <summary>
/// The agent (and optionally model) that answers in one place, and the list to pick another one from (issue 5696). The place says who sits there and does the switch; this class shows a choice at once,
/// puts the old name back when the place refuses it, and lets go of it once the place itself names an agent again.
/// </summary>
internal sealed partial class ModelPickerViewModel : ObservableObject
{
    private const char ChoiceSeparator = '\u001f';
    private static readonly string[] _placeProperties = [nameof(IsShown), nameof(IsOpenable), nameof(Text), nameof(Name), nameof(Tip), nameof(SelectedId)];

    private readonly ISindriApi _api;
    private readonly Func<Uri?> _url;
    private readonly Func<ModelPickerSelection, CancellationToken, Task<bool>> _choose;
    private readonly bool _pickModel;
    private readonly string? _emptyLabel;
    private readonly IReadOnlyList<string>? _only;

    private ModelPickerPlace? _place;
    private Choice? _choice;
    private IReadOnlyList<AgentChoiceView> _agents = [];
    private bool _isReading;
    private bool _wasRead;
    private string _failed = string.Empty;

    /// <summary>Creates an agent-only picker for places that switch only the agent.</summary>
    /// <param name="api">Reads the agents.</param>
    /// <param name="url">The control plane, or null while there is none.</param>
    /// <param name="choose">Switches the place to an agent: true once it is taken, false when it was refused and the place has said why.</param>
    internal ModelPickerViewModel(ISindriApi api, Func<Uri?> url, Func<string, CancellationToken, Task<bool>> choose)
        : this(api, url, (selection, cancellationToken) => choose(selection.Agent, cancellationToken))
    {
    }

    /// <summary>Creates a picker that can offer each agent's models and an optional empty choice.</summary>
    /// <param name="api">Reads the agents.</param>
    /// <param name="url">The control plane, or null while there is none.</param>
    /// <param name="choose">Applies the chosen agent and optional model: true once taken, false when refused.</param>
    /// <param name="options">Picker mode options, or null for agent-only mode.</param>
    internal ModelPickerViewModel(
        ISindriApi api,
        Func<Uri?> url,
        Func<ModelPickerSelection, CancellationToken, Task<bool>> choose,
        ModelPickerOptions? options = null)
    {
        (_api, _url, _choose) = (api, url, choose);
        (_pickModel, _emptyLabel, _only) = (options?.PickModel == true, options?.EmptyLabel, options?.Only);
    }

    // what a person picked, and what the place showed at that moment
    private sealed class Choice(string agent, string? model, string mark)
    {
        internal string Agent { get; } = agent;

        internal string? Model { get; } = model;

        internal string Mark { get; } = mark;

        internal bool IsTaken { get; set; }
    }

    private string Agent => _choice?.Agent ?? _place?.Agent ?? string.Empty;

    private string? CurrentModel => _choice is not null ? _choice.Model : _place?.Model;

    /// <summary>The flyout's heading and accessible name.</summary>
    public string Heading => _pickModel ? Labels.PickerStepHeading : Labels.PickerHeading;

    /// <summary>True where an agent sits, where a locked place is shown, or where an empty choice is offered.</summary>
    public bool IsShown => _place is { } place && (Agent.Length > 0 || place.Locked is not null || _emptyLabel is not null);

    /// <summary>False while the agent of the place can't be switched; <see cref="Tip"/> says why.</summary>
    public bool IsOpenable => _place is { Locked: null };

    /// <summary>The agent, with its model when the place knows it, or the empty label.</summary>
    public string Text => Agent.Length == 0 ? (_emptyLabel ?? Labels.PickerUnknownAgent) : CurrentModel is { Length: > 0 } model ? $"{Agent} · {model}" : Agent;

    /// <summary>The button's accessible name.</summary>
    public string Name => Agent.Length == 0 && _emptyLabel is null ? Labels.PickerUnknownAgent : Labels.PickerName(Text);

    /// <summary>What a press does, or why there is none.</summary>
    public string Tip => _place?.Locked ?? (_pickModel ? Labels.PickerStepTip(Text) : Labels.PickerTip(Text));

    /// <summary>The agents (and their models in model-picking mode), in Sindri's order. The same list stays until a row changes, so a read keeps the focus in it.</summary>
    public IReadOnlyList<PickerGroup> Groups { get; private set => Set(ref field, value); } = [];

    /// <summary>The row of the agent (or agent and model) that is shown.</summary>
    public string SelectedId => _pickModel ? Encode(Agent, CurrentModel) : Agent;

    /// <summary>What to know about the list: that it is read, that the read failed, or that it is empty.</summary>
    public string StatusText => _failed.Length > 0 ? Labels.PickerFailed(_failed)
        : _agents.Count > 0 ? string.Empty
        : _isReading ? Labels.PickerReading
        : _wasRead ? Labels.PickerNone : string.Empty;

    /// <summary>True when there is something to say under the list.</summary>
    public bool HasStatus => StatusText.Length > 0;

    /// <summary>True when the last read failed.</summary>
    public bool CanTryAgain => _failed.Length > 0;

    /// <summary>Shows what the place says now.</summary>
    /// <param name="place">The place as read, or null when nothing is known.</param>
    internal void Show(ModelPickerPlace? place)
    {
        if (!string.Equals(_place?.Key, place?.Key, StringComparison.Ordinal))
        {
            _choice = null;
        }

        _place = place;
        Changed();
    }

    /// <summary>Reads the agents; the rows of the last read stay until it answers.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends with the read.</returns>
    internal async Task Load(CancellationToken cancellationToken)
    {
        if (_isReading || _url() is not { } at)
        {
            return;
        }

        (_isReading, _failed) = (true, string.Empty);
        StatusChanged();
        try
        {
            var read = await _api.AgentChoices(at, cancellationToken).ConfigureAwait(true);
            _failed = read.IsError ? FailureText(read.Error) : string.Empty;
            if (read.IsSuccess)
            {
                (_agents, _wasRead) = ([.. (read.Value.Agents ?? []).Where(a => _only?.Contains(a.Id, StringComparer.Ordinal) != false)], true);
            }
        }
        finally
        {
            _isReading = false;
            Changed();
            StatusChanged();
        }
    }

    /// <summary>Switches the place to a picked row id. Nothing is sent for the current selection, an unavailable agent, or a second choice before the first is answered.</summary>
    /// <param name="choiceId">The picked row's id.</param>
    /// <param name="cancellationToken">Cancels the switch.</param>
    /// <returns>A task that ends once the place has answered.</returns>
    internal Task Choose(string choiceId, CancellationToken cancellationToken)
    {
        var (agent, model) = _pickModel ? Decode(choiceId) : (choiceId, null);
        return Choose(agent, model, cancellationToken);
    }

    /// <summary>Switches the place to an agent and optional model.</summary>
    /// <param name="agent">The agent's wire id, or empty when an empty label is configured.</param>
    /// <param name="model">The model's id, or null for the agent's default.</param>
    /// <param name="cancellationToken">Cancels the switch.</param>
    /// <returns>A task that ends once the place has answered.</returns>
    internal async Task Choose(string agent, string? model, CancellationToken cancellationToken)
    {
        var cleanModel = model is { Length: > 0 } text ? text : null;
        if (_choice is { IsTaken: false } || _place is not { Locked: null } place || IsSameSelection(agent, cleanModel) || !CanChoose(agent, cleanModel))
        {
            return;
        }

        var choice = new Choice(agent, cleanModel, place.Mark);
        _choice = choice;
        Changed();
        var taken = false;
        try
        {
            taken = await _choose(new ModelPickerSelection(agent, cleanModel), cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            if (ReferenceEquals(_choice, choice))   // why: another place may be open by now
            {
                choice.IsTaken = taken;
                _choice = taken ? choice : null;
                Changed();
            }
        }
    }

    private void Changed()
    {
        // why: a read from before the switch still names the old agent, so the choice goes only when the place locks, matches the choice, or its mark changed
        if (_choice is { IsTaken: true } taken && _place is { } place && ClearedBy(place, taken))
        {
            _choice = null;
        }

        var groups = BuildGroups();
        if (!GroupsEqual(Groups, groups))
        {
            Groups = groups;
        }

        foreach (var name in _placeProperties)
        {
            OnChanged(name);
        }
    }

    private void StatusChanged()
    {
        OnChanged(nameof(StatusText));
        OnChanged(nameof(HasStatus));
        OnChanged(nameof(CanTryAgain));
    }

    /// <summary>The words for a refused call: its message, else its code.</summary>
    /// <param name="error">The refusal.</param>
    /// <returns>Never empty.</returns>
    internal static string FailureText(Error error) =>
        VisibleText.Clean(error.Message) is { Length: > 0 } text ? text
        : VisibleText.Clean(error.Code) is { Length: > 0 } code ? code
        : Labels.PickerFailedUnknown;
}
