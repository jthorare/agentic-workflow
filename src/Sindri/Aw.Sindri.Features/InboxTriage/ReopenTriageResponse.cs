using Aw.Sindri.Core.Triage;

namespace Aw.Sindri.Features.InboxTriage;

/// <summary>The row after the reopen.</summary>
/// <param name="Key">The triage row's key.</param>
/// <param name="State">Open once the owner reopened a held question.</param>
internal sealed record ReopenTriageResponse(string Key, TriageState State);
