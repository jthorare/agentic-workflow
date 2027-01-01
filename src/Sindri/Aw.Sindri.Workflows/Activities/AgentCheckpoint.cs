namespace Aw.Sindri.Infrastructure.Workflows.Activities;

internal sealed record AgentCheckpoint(TurnCheckpoint Turn, int PivotCount, IReadOnlyList<AgentTimerSignal> Timers,
    IReadOnlyList<string> Delivered, IReadOnlyList<string> Untyped);
