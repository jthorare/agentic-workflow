namespace Aw.RemoteLink.Core;

/// <summary>An opened session, or the outcome that stops the dial.</summary>
/// <param name="Session">The session, or null.</param>
/// <param name="Stop">Why there is none.</param>
internal sealed record OpenedSession(ISshSession? Session, DialOutcome? Stop);
