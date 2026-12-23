namespace Aw.Sindri.Ui.Api.Workflows;

/// <summary>The question a waiting step asks, as GET /sindri/workflow-runs/{run} serves it.</summary>
internal sealed record StepQuestionView(string Question, IReadOnlyList<string>? Choices = null, string? Observed = null, string? Recommended = null, long? Ask = null, bool FreeText = false);
