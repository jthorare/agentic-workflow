namespace Aw.Sindri.Contracts.Boards;

/// <summary>Body of POST /sindri/mate/asks/{id}/answer.</summary>
/// <param name="Answer">The answer text.</param>
public sealed record AnswerMateAskBody(string Answer);
