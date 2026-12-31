namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The body of an answer: one of 'text' and 'choice'. Both default to null: the JSON options require every constructor parameter without a default, so a body with one key would not bind.</summary>
/// <param name="Text">A free-text answer, or null.</param>
/// <param name="Choice">One of the question's choices, or null.</param>
/// <param name="Item">The item inside a 'for_each' body the answer is for (items count from 1), or null for a node outside a loop.</param>
/// <param name="Ask">The version of the question the caller saw, or null: with it, an answer to a question that was answered or replaced is refused (SND-HOME-017, SND-HOME-018).</param>
/// <param name="Note">Words to keep beside the answer, or null.</param>
public sealed record AnswerQuestionBody(string? Text = null, string? Choice = null, int? Item = null, long? Ask = null, string? Note = null);
