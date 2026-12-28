using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The agent of the Add card form (<see cref="BoardColumnViewModel"/>, continued; issue 7014).</summary>
internal sealed partial class BoardColumnViewModel
{
    /// <summary>The agents Sindri offers a new card.</summary>
    public ObservableCollection<RailAgentChoice> AddAgents { get; } = [];

    /// <summary>True when the form has its list of agents.</summary>
    public bool ShowAddAgent => AddAgents.Count > 0;

    /// <summary>The agent "Add and start" takes.</summary>
    public RailAgentChoice? AddAgent { get; set; }

    /// <summary>What to know about the shown agent.</summary>
    public string AddAgentNote { get; } = string.Empty;
}
