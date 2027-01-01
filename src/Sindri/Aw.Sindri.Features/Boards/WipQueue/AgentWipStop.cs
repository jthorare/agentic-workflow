namespace Aw.Sindri.Features.Boards.WipQueue;

/// <summary>Which limit keeps a card's agent from starting.</summary>
internal enum AgentWipStop
{
    /// <summary>None: the agent may start.</summary>
    None,

    /// <summary>The profile's 'boards.maxConcurrentAgents'.</summary>
    Host,

    /// <summary>The board's own limit.</summary>
    Board,
}
