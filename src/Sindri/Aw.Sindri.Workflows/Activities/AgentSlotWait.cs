namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>Asks how long jobs in a step's worktree waited for a build slot (#6323).</summary>
/// <param name="Worktree">The step's worktree.</param>
/// <param name="Since">When the step's session started.</param>
/// <param name="Now">The end of the span.</param>
internal sealed record AgentSlotWait(string Worktree, DateTimeOffset Since, DateTimeOffset Now);
