namespace Aw.Sindri.Ui.Api;

/// <summary>The body of POST /sindri/workflow-runs/{run}/nodes/{node}/answer.</summary>
/// <param name="Text">The answer in words, or null.</param>
/// <param name="Item">The item of a question that is asked per item, or null.</param>
/// <param name="Choice">The choice tapped, for a question that offers choices; <paramref name="Text"/> is null then.</param>
internal sealed record AnswerQuestionBodyView(string? Text, int? Item = null, string? Choice = null);
