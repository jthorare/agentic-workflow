namespace Aw.Sindri.Contracts.Workflows;

/// <summary>GET /sindri/workflow-runs/{run}'s 'tokens' (#3805): what the run's prompt and run_agent nodes used, and its budget.</summary>
/// <param name="Used">The tokens used so far.</param>
/// <param name="Budget">The run's cap, or null when it has none.</param>
/// <param name="OverBudget">True when the run ended on its own budget (#4657); false for any other run, and for a Sindri that does not serve it.</param>
public sealed record WorkflowRunTokens(long Used, long? Budget, bool OverBudget = false)
{
    /// <inheritdoc />
    public override string ToString() => "WorkflowRunTokens(hidden)";
}
