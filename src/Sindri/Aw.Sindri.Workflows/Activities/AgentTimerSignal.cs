namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>The 'agent-timer' signal (issue 5555): a timer of a 'run_agent' node was armed, or it fired.</summary>
/// <param name="Node">The node.</param>
/// <param name="ItemIndex">The item's position, 0 for a node that runs once.</param>
/// <param name="Timer">The timer's id.</param>
/// <param name="Fired">False when armed, true when its time came.</param>
internal sealed record AgentTimerSignal(string Node, int ItemIndex, string Timer, bool Fired);
