using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.InboxTriage;

/// <summary>Puts a held question back for triage.</summary>
/// <param name="Key">The triage row's key (the needs-you row id of the question).</param>
internal sealed record ReopenTriageRequest(string Key) : ICommand<ReopenTriageResponse>;
