using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>POST /sindri/linear/triage/{key}/act (#5249): owner-only triage action with <c language="text">LinearClientId</c> idempotency.</summary>
/// <param name="Key">Linear issue key (for example 'SPL-301').</param>
/// <param name="Action">One of 'accept', 'accept_and_start', 'send_to_board', 'decline', 'duplicate', 'snooze'.</param>
/// <param name="ClientId">Idempotency UUID (<c language="text">LinearClientId</c>); a retry with the same id replays the recorded outcome without duplicating writes or workflow runs.</param>
/// <param name="DuplicateOf">Optional duplicate issue key when <paramref name="Action"/> is 'duplicate'.</param>
/// <param name="SnoozeHours">Optional snooze duration in hours when <paramref name="Action"/> is 'snooze' (default 24).</param>
/// <param name="Repo">Optional destination repository override when <paramref name="Action"/> is 'accept_and_start'.</param>
internal sealed record ActLinearTriageRequest(
    string Key,
    string Action,
    string ClientId,
    string? DuplicateOf = null,
    int? SnoozeHours = null,
    string? Repo = null) : ICommand<ActLinearTriageResponse>;
