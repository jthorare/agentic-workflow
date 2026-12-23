namespace Aw.Sindri.Ui.Api;

/// <summary>The body of POST /sindri/workflow-runs/{run}/nodes/{node}/answer.</summary>
/// <param name="Text">The answer.</param>
/// <param name="Item">The item of a question that is asked per item, or null.</param>
internal sealed record AnswerQuestionBodyView(string Text, int? Item = null);
