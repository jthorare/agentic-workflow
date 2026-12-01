namespace Aw.Sindri.Ui.Api.Workflows;

/// <summary>The "tested" fact of a workflow's shown revision (#3200): its newest test run succeeded.</summary>
/// <param name="Run">The test run's id.</param>
/// <param name="Mode">"fenced", "model" or "agents".</param>
internal sealed record WorkflowTested(string Run, string Mode);
