namespace Aw.Sindri.Features.Boards;

/// <summary>The answer that was passed on.</summary>
/// <param name="Card">The card.</param>
/// <param name="Question">The question.</param>
/// <param name="Choice">The choice.</param>
public sealed record AnswerForOwnerResponse(string Card, string Question, string Choice);
