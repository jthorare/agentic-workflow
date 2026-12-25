namespace Aw.Sindri.Ui.Api.Workflows;

/// <summary>POST /sindri/workflow-runs/{run}/nodes/{node}/answer: a text or a choice, the item of a loop (null outside one), the version of the question and a note that goes with the answer.</summary>
internal sealed record AnswerStepBody(string? Text = null, string? Choice = null, int? Item = null, long? Ask = null, string? Note = null);
