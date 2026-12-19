namespace Aw.Sindri.Core.Events;

/// <summary>Payload of 'triage.reopened' (Boards PR 7): the owner put a held question back for triage.</summary>
/// <param name="Key">The triage row's key (the needs-you row id of the question).</param>
public sealed record TriageReopened(string Key);
