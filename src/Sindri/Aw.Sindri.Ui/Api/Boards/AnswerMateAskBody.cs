namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>Body of POST /sindri/mate/asks/{id}/answer.</summary>
/// <param name="Answer">The answer text.</param>
internal sealed record AnswerMateAskBody(string Answer);
