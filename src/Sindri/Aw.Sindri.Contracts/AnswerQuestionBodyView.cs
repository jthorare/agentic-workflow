namespace Aw.Sindri.Contracts;

/// <summary>The body of POST /sindri/workflow-runs/{run}/nodes/{node}/answer.</summary>
/// <param name="Text">The answer in words, or null.</param>
/// <param name="Item">The item of a question that is asked per item, or null.</param>
/// <param name="Choice">The choice tapped, for a question that offers choices; <paramref name="Text"/> is null then.</param>
/// <param name="Ask">The row's 'ask' as it was shown, or null when the row has none.</param>
public sealed record AnswerQuestionBodyView(string? Text, int? Item = null, string? Choice = null, long? Ask = null);
