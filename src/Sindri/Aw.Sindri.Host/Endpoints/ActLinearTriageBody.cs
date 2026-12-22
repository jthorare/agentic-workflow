using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>Request body for POST /sindri/linear/triage/{key}/act (#5249).</summary>
/// <param name="Action">One of 'accept', 'accept_and_start', 'send_to_board', 'decline', 'duplicate', 'snooze'.</param>
/// <param name="ClientId">Caller idempotency UUID (<c language="text">LinearClientId</c>).</param>
/// <param name="DuplicateOf">Optional duplicate issue key.</param>
/// <param name="SnoozeHours">Optional snooze duration in hours (default 24).</param>
/// <param name="Repo">Optional destination repository name for 'accept_and_start'.</param>
internal sealed record ActLinearTriageBody(string Action, string ClientId, string? DuplicateOf = null, int? SnoozeHours = null, string? Repo = null)
{
    internal ActLinearTriageRequest ToRequest(string key) => new(key, Action, ClientId, DuplicateOf, SnoozeHours, Repo);
}
