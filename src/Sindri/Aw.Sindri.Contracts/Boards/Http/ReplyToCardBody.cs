namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>ReplyToCardBody on the HTTP API.</summary>
public sealed record ReplyToCardBody(string ReplyId, string Text, long ExpectedVersion, string ExpectedTarget, IReadOnlyList<string>? Accepts = null);
