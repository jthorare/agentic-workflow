namespace Aw.Sindri.Contracts.Boards;

/// <summary>What became of a wake.</summary>
/// <param name="RequestId">The request's id.</param>
/// <param name="Outcome">What happened to the message.</param>
/// <param name="Note">Why the conversation is new, or why the message waits.</param>
/// <param name="Warning">What to watch out for.</param>
/// <param name="Session">The session that was started or resumed, so the panel can follow it; null when the answer names none.</param>
public sealed record CardWakeResult(string RequestId = "", string Outcome = "", string? Note = null, string? Warning = null, string? Session = null);
