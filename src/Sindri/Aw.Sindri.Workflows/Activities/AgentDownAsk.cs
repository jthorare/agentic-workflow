namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>Asks how long Sindri was stopped while a step's session worked (issue 6025).</summary>
/// <param name="Since">When the step's session started.</param>
/// <param name="Now">The end of the span.</param>
internal sealed record AgentDownAsk(DateTimeOffset Since, DateTimeOffset Now);
