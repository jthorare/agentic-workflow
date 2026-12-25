namespace Aw.Sindri.Core.Sessions;

/// <summary>Outcome of focusing a live session's terminal (collector spec CA-4).</summary>
public sealed record SessionFocusOutcome(string Outcome, string Method, string Text, IReadOnlyList<string>? Copy = null);
