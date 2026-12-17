namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>Who reviewed, as serve knows it from the reviewer's launch: never from the caller.</summary>
/// <param name="Session">The session id the host reported for the launch.</param>
/// <param name="Provider">The launch's agent (claude-code, codex, cursor, antigravity).</param>
public sealed record ReceiptReviewer(string Session, string Provider);
