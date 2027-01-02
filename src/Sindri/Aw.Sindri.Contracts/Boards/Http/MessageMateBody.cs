namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>MessageMateBody on the HTTP API.</summary>
public sealed record MessageMateBody(string Id, string Text, string Conversation);
