namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>AskMateBody on the HTTP API.</summary>
public sealed record AskMateBody(string Id, string Card, string Question, int? TimeoutSeconds = null);
