using System.Collections.ObjectModel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The agent of the Add card form (<see cref="BoardColumnViewModel"/>, continued; issue 7014).</summary>
internal sealed partial class BoardColumnViewModel
{
    private AgentOffer _offer = new([], Picked: null);

    /// <summary>The agents Sindri offers a new card.</summary>
    public ObservableCollection<RailAgentChoice> AddAgents { get; } = [];

    /// <summary>True when the form has its list of agents.</summary>
    public bool ShowAddAgent => AddAgents.Count > 0;

    /// <summary>The agent "Add and start" takes.</summary>
    public RailAgentChoice? AddAgent
    {
        get => _offer.Shown(AddAgents);
        set
        {
            if (value is not null && _offer.IsPick(value))
            {
                PickAgent(value.Id);
            }
        }
    }

    /// <summary>What to know about the shown agent before pressing "Add and start"; empty for Claude Code that can start.</summary>
    public string AddAgentNote => AgentOffer.Note(AddAgent);

    /// <summary>True when a line shows under the list of agents.</summary>
    public bool ShowAddAgentNote => AddAgentNote.Length > 0;

    /// <summary>The tooltip of "Add and start".</summary>
    public string AddAndStartTip => ShowAddAgent ? Labels.BoardAddAndStartListTip : Labels.BoardAddAndStartTip;

    /// <summary>The agent a person picked in the form, for its start to name; null when nothing was changed.</summary>
    internal string? NamedAgent => _offer.Named;

    /// <summary>Lists the agents a new card can start with; a pick stays.</summary>
    /// <param name="agents">The agents, as served.</param>
    internal void OfferAgents(IReadOnlyList<CardSeatChoiceView> agents)
    {
        _offer = _offer with { Offered = agents };
        Patch.To(AddAgents, _offer.Lines);
        OnChanged(nameof(ShowAddAgent));
        OnChanged(nameof(AddAndStartTip));
        AgentChanged();
    }

    private void PickAgent(string? agent)
    {
        _offer = _offer with { Picked = agent };
        AgentChanged();
    }

    private void AgentChanged()
    {
        OnChanged(nameof(AddAgent));
        OnChanged(nameof(AddAgentNote));
        OnChanged(nameof(ShowAddAgentNote));
    }
}
