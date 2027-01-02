using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The newest test of the shown revision passed (Workflows page spec §3.2, §5.3). The shown revision has no such field when its newest test failed or it was never tested.</summary>
/// <param name="Run">The test run that passed.</param>
/// <param name="Mode">How it ran: 'fenced', 'model' (with the model) or 'agents' (with agents).</param>
public sealed record TestedView(WorkflowRunId Run, string Mode);
