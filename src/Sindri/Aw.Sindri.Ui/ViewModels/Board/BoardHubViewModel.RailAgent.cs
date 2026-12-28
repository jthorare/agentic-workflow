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

            _agentChoices[id] = value.Id;
            Changed(nameof(RailAgent), nameof(RailAgentNote), nameof(ShowRailAgentNote));
        }
    }

    /// <summary>What to know about the chosen agent before pressing Start; empty for Claude Code.</summary>
    public string RailAgentNote => RailAgent is { } agent && !string.Equals(agent.Id, FirstAgent, StringComparison.Ordinal) ? Labels.RailAgentInTerminal : string.Empty;

    /// <summary>True when a line shows under the list of agents.</summary>
    public bool ShowRailAgentNote => ShowRailAgent && RailAgentNote.Length > 0;

    private IReadOnlyList<CardSeatChoiceView> OfferedAgents => Seat?.Agent?.Choices ?? [];

    // the person's pick, while it is still offered; else the card's own agent
    private string? ChosenAgent(string card)
    {
        var offered = OfferedAgents;
        return _agentChoices.TryGetValue(card, out var chosen) && offered.Any(a => a.Missing is null && string.Equals(a.Id, chosen, StringComparison.Ordinal))
            ? chosen
            : offered.FirstOrDefault(static a => a.Picked)?.Id;
    }

    // the agent a Start names: none unless the person picked another one than the card's
    private string? NamedAgent(string card) =>
        ChosenAgent(card) is { } chosen && OfferedAgents.FirstOrDefault(static a => a.Picked) is { } own && !string.Equals(own.Id, chosen, StringComparison.Ordinal) ? chosen : null;

    private void SyncAgents() =>
        Patch.To(RailAgents, [.. OfferedAgents.Select(static a => new RailAgentChoice(a.Id, a.Missing is null ? a.Name : $"{a.Name} ({a.Missing})", a.Missing is null))]);

    private void RailChanged()
    {
        TellCard();
        SyncAgents();
        Changed(nameof(ShowRailAgent), nameof(RailAgent), nameof(RailAgentNote), nameof(ShowRailAgentNote), nameof(HasRailScreen), nameof(ShowRailEmpty), nameof(ShowRailButton), nameof(ShowRailResume), nameof(ShowRailBody), nameof(ShowRailBar), nameof(RailResumes), nameof(RailButtonText), nameof(RailTitle), nameof(RailBody), nameof(RailBarText), nameof(ShowRailRepo), nameof(RailRepo));
    }
}
