using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Controls;

/// <summary>
/// The agent that answers in one place, and the list to pick another one from (issue 5696). The place says who sits there and does the switch; this class shows a choice at once,
/// puts the old name back when the place refuses it, and lets go of it once the place itself names an agent again.
/// </summary>
/// <param name="api">Reads the agents.</param>
/// <param name="url">The control plane, or null while there is none.</param>
/// <param name="choose">Switches the place to an agent: true once it is taken, false when it was refused and the place has said why.</param>
internal sealed class ModelPickerViewModel(ISindriApi api, Func<Uri?> url, Func<string, CancellationToken, Task<bool>> choose) : ObservableObject
{
    private static readonly string[] _placeProperties = [nameof(IsShown), nameof(IsOpenable), nameof(Text), nameof(Name), nameof(Tip), nameof(SelectedId)];

    private ModelPickerPlace? _place;
    private Choice? _choice;
    private IReadOnlyList<AgentChoiceView> _agents = [];
    private bool _isReading;
    private bool _wasRead;
    private string _failed = string.Empty;

    // what a person picked, and what the place showed at that moment
    private sealed class Choice(string agent, string mark)
    {
        internal string Agent { get; } = agent;

        internal string Mark { get; } = mark;

        internal bool IsTaken { get; set; }
    }

    private string Agent => _choice?.Agent ?? _place?.Agent ?? string.Empty;

    /// <summary>True where an agent sits, also one that can't be switched.</summary>
    public bool IsShown => _place is { } place && (Agent.Length > 0 || place.Locked is not null);

    /// <summary>False while the agent of the place can't be switched; <see cref="Tip"/> says why.</summary>
    public bool IsOpenable => _place is { Locked: null };

    /// <summary>The agent, with its model when the place knows it.</summary>
    public string Text => Agent.Length == 0 ? Labels.PickerUnknownAgent : _choice is null && _place?.Model is { } model ? $"{Agent} · {model}" : Agent;

    /// <summary>The button's accessible name.</summary>
    public string Name => Agent.Length == 0 ? Labels.PickerUnknownAgent : Labels.PickerName(Text);

    /// <summary>What a press does, or why there is none.</summary>
    public string Tip => _place?.Locked ?? Labels.PickerTip(Text);

    /// <summary>The agents, in Sindri's order. The same list stays until a row changes, so a read keeps the focus in it.</summary>
    public IReadOnlyList<PickerGroup> Groups { get; private set => Set(ref field, value); } = [];

    /// <summary>The row of the agent that is shown.</summary>
    public string SelectedId => Agent;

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
        if (_isReading || url() is not { } at)
        {
            return;
        }

        (_isReading, _failed) = (true, string.Empty);
        StatusChanged();
        try
        {
            var read = await api.AgentChoices(at, cancellationToken).ConfigureAwait(true);
            _failed = read.IsError ? FailureText(read.Error) : string.Empty;
            (_agents, _wasRead) = read.IsError ? (_agents, _wasRead) : (read.Value.Agents ?? [], true);
        }
        finally
        {
            _isReading = false;
            Changed();
            StatusChanged();
        }
    }

    /// <summary>Switches the place to an agent. Nothing is sent for the agent that sits there, one that can't start, or a second choice before the first is answered.</summary>
    /// <param name="agent">The agent's wire id.</param>
    /// <param name="cancellationToken">Cancels the switch.</param>
    /// <returns>A task that ends once the place has answered.</returns>
    internal async Task Choose(string agent, CancellationToken cancellationToken)
    {
        if (_choice is { IsTaken: false } || _place is not { Locked: null } place || string.Equals(agent, Agent, StringComparison.Ordinal)
            || !_agents.Any(a => a.CanStart && string.Equals(a.Id, agent, StringComparison.Ordinal)))
        {
            return;
        }

        var choice = new Choice(agent, place.Mark);
        _choice = choice;
        Changed();
        var taken = false;
        try
        {
            taken = await choose(agent, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            if (ReferenceEquals(_choice, choice))   // why: another card may be open by now
            {
                choice.IsTaken = taken;
                _choice = taken ? choice : null;
                Changed();
            }
        }
    }

    private void Changed()
    {
        // why: a read from before the switch still names the old agent, so the choice goes only when the place locks, another conversation sits there, its start failed, or the place names it too
        if (_choice is { IsTaken: true } taken && _place is { } place
            && (place.Locked is not null
                || (place.Agent.Length > 0 && (string.Equals(place.Agent, taken.Agent, StringComparison.Ordinal) || !string.Equals(place.Mark, taken.Mark, StringComparison.Ordinal)))))
        {
            _choice = null;
        }

        IReadOnlyList<PickerItem> rows = [.. _agents.Select(Row)];
        if (!rows.SequenceEqual(Groups.SelectMany(static g => g.Items)))
        {
            Groups = rows.Count == 0 ? [] : [new PickerGroup(string.Empty, rows)];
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

    private static string FailureText(Error error) =>
        VisibleText.Clean(error.Message) is { Length: > 0 } text ? text
        : VisibleText.Clean(error.Code) is { Length: > 0 } code ? code
        : Labels.PickerFailedUnknown;

    private PickerItem Row(AgentChoiceView agent)
    {
        var id = agent.Id ?? string.Empty;
        var switching = _choice is { IsTaken: false } choice ? Labels.PickerSwitching(choice.Agent) : null;
        var why = agent.CanStart ? switching : VisibleText.Clean(agent.Why);
        var names = agent.Models?.Select(static m => VisibleText.Clean(m.Name)).Where(static n => n.Length > 0).ToArray();
        var models = names is { Length: > 0 } ? Labels.PickerModels(string.Join(", ", names)) : VisibleText.Clean(agent.ModelsProblem);
        return new PickerItem(id, VisibleText.Clean(agent.Name), why is null, why, models.Length > 0 ? models : null);
    }
}
