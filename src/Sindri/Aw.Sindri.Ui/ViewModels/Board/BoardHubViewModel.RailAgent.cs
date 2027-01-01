using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The agent a person chooses for a card's next Start (<see cref="BoardHubViewModel"/>, continued; issue 6916).</summary>
internal sealed partial class BoardHubViewModel
{
    private readonly Dictionary<string, string> _agentChoices = new(StringComparer.Ordinal);   // by card

    /// <summary>The agents Sindri offers the selected card.</summary>
    public ObservableCollection<RailAgentChoice> RailAgents { get; } = [];

    /// <summary>True when the empty terminal has its list of agents.</summary>
    public bool ShowRailAgent => ShowRailButton && RailAgents.Count > 0;

    /// <summary>The agent the selected card's next Start takes.</summary>
    public RailAgentChoice? RailAgent
    {
        get => SelectedCard is { Id: var id } ? OfferTo(id).Shown(RailAgents) : null;
        set
        {
            if (SelectedCard is not { Id: var id } || value is null || !OfferTo(id).IsPick(value))
            {
                return;   // the list lets go of its choice when another card is opened; the card keeps its own
            }

            _agentChoices[id] = value.Id;
            Changed(nameof(RailAgent), nameof(RailAgentNote), nameof(ShowRailAgentNote));
        }
    }

    /// <summary>What to know about the shown agent before pressing Start; empty for Claude Code that can start.</summary>
    public string RailAgentNote => AgentOffer.Note(RailAgent);

    /// <summary>True when a line shows under the list of agents.</summary>
    public bool ShowRailAgentNote => ShowRailAgent && RailAgentNote.Length > 0;

    private AgentOffer OfferTo(string card) => new(Seat?.Agent?.Choices ?? [], _agentChoices.GetValueOrDefault(card));

    private void SyncAgents() => Patch.To(RailAgents, OfferTo(string.Empty).Lines);

    private void RailChanged()
    {
        TellCard();
        SyncAgents();
        SyncCardAgent();
        Changed(nameof(ShowRailAgent), nameof(RailAgent), nameof(RailAgentNote), nameof(ShowRailAgentNote), nameof(HasRailScreen), nameof(ShowRailEmpty), nameof(ShowRailButton), nameof(ShowRailResume), nameof(ShowRailBody), nameof(ShowRailBar), nameof(RailResumes), nameof(RailButtonText), nameof(RailTitle), nameof(RailBody), nameof(RailBarText), nameof(ShowRailRepo), nameof(RailRepo));
    }
}
