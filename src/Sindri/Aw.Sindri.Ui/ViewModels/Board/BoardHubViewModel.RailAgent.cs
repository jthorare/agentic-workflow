using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The agent a person chooses for a card's next Start (<see cref="BoardHubViewModel"/>, continued; issue 6916).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>The agents Sindri offers the selected card.</summary>
    public ObservableCollection<RailAgentChoice> RailAgents { get; } = [];

    /// <summary>True when the empty terminal has its list of agents.</summary>
    public bool ShowRailAgent => false;

    /// <summary>The agent the selected card's next Start takes.</summary>
    public RailAgentChoice? RailAgent { get; set; }

    /// <summary>What to know about the chosen agent before pressing Start; empty for Claude Code.</summary>
    public string RailAgentNote => string.Empty;
}
