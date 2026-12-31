namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>A closed session whose next launch has not started. The reference includes the turn, previous agent, launch and brief.</summary>
internal sealed record TurnCheckpoint(AgentNodeRef PendingSwitch, AgentNodeLaunched Previous, string? Reason, TimeSpan Left,
    string? StartHead, int Spent, int Sequence);
