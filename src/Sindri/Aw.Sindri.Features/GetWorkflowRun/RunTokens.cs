namespace Aw.Sindri.Features.GetWorkflowRun;

/// <summary>The tokens a run used against its budget (#3805): the run page's "N / M tokens".</summary>
/// <param name="Used">The tokens its 'prompt' and 'run_agent' node runs used, summed over their usage.</param>
/// <param name="Budget">The cap the run started with; for a run with none kept, its spec's 'budget.tokens'; null when it has none (never the profile's budget as it is now, #4657).</param>
/// <param name="OverBudget">True when the run ended on its own budget: its own error is SND-GRAPH-135. A run whose called run ended on that run's budget is false (#4657).</param>
internal sealed record RunTokens(long Used, long? Budget, bool OverBudget = false);
