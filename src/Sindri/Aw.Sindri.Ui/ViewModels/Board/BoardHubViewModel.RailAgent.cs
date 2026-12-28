using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The agent a person chooses for a card's next Start (<see cref="BoardHubViewModel"/>, continued; issue 6916).</summary>
internal sealed partial class BoardHubViewModel
{
    private const string FirstAgent = "claude-code";

    private readonly Dictionary<string, string> _agentChoices = new(StringComparer.Ordinal);   // by card

    /// <summary>The agents Sindri offers the selected card.</summary>
    public ObservableCollection<RailAgentChoice> RailAgents { get; } = [];

    /// <summary>True when the empty terminal has its list of agents.</summary>
    public bool ShowRailAgent => ShowRailButton && RailAgents.Count > 0;

    /// <summary>The agent the selected card's next Start takes.</summary>
    public RailAgentChoice? RailAgent
    {
        get => SelectedCard is { Id: var id } && ChosenAgent(id) is { } chosen ? RailAgents.FirstOrDefault(a => string.Equals(a.Id, chosen, StringComparison.Ordinal)) : null;
        set
        {
            if (SelectedCard is not { Id: var id } || value is not { Enabled: true })
            {
                return;   // the list lets go of its choice when another card is opened; the card keeps its own
            }

            if (!_agentChoices.ContainsKey(id) && string.Equals(value.Id, ChosenAgent(id), StringComparison.Ordinal))
            {
                return;   // the list writing back the line it was given is no pick
            }

            _agentChoices[id] = value.Id;
            Changed(nameof(RailAgent), nameof(RailAgentNote), nameof(ShowRailAgentNote));
        }
    }

    /// <summary>What to know about the shown agent before pressing Start; empty for Claude Code that can start.</summary>
    public string RailAgentNote => RailAgent switch
    {
        { Enabled: false } => Labels.RailAgentCannotStart,
        { } agent when !string.Equals(agent.Id, FirstAgent, StringComparison.Ordinal) => Labels.RailAgentInTerminal,
        _ => string.Empty,
    };

    /// <summary>True when a line shows under the list of agents.</summary>
    public bool ShowRailAgentNote => ShowRailAgent && RailAgentNote.Length > 0;

    private IReadOnlyList<CardSeatChoiceView> OfferedAgents => Seat?.Agent?.Choices ?? [];

    // the person's pick, while it is still offered and can start; a Start names it, so what the list shows is what starts
    private string? NamedAgent(string card) =>
        _agentChoices.TryGetValue(card, out var chosen) && OfferedAgents.Any(a => a.Missing is null && string.Equals(a.Id, chosen, StringComparison.Ordinal)) ? chosen : null;

    // what the list shows: the pick, else the line of the card's own agent
    private string? ChosenAgent(string card) => NamedAgent(card) ?? OfferedAgents.FirstOrDefault(static a => a.Picked)?.Id;

    private void SyncAgents() =>
        Patch.To(RailAgents, [.. OfferedAgents.Select(static a => new RailAgentChoice(a.Id, a.Missing is null ? a.Name : $"{a.Name} ({a.Missing})", a.Missing is null))]);

    private void RailChanged()
    {
        TellCard();
        SyncAgents();
        Changed(nameof(ShowRailAgent), nameof(RailAgent), nameof(RailAgentNote), nameof(ShowRailAgentNote), nameof(HasRailScreen), nameof(ShowRailEmpty), nameof(ShowRailButton), nameof(ShowRailResume), nameof(ShowRailBody), nameof(ShowRailBar), nameof(RailResumes), nameof(RailButtonText), nameof(RailTitle), nameof(RailBody), nameof(RailBarText), nameof(ShowRailRepo), nameof(RailRepo));
    }
}
