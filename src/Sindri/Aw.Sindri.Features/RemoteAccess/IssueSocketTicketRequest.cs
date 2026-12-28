using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>
/// A paired device's page asks for a ticket that opens one WebSocket (POST /app/ticket on the remote port). An issue, like the other one-time values: it
/// answers the ticket once and appends no domain event.
/// </summary>
/// <param name="Path">The path of the socket the page will open.</param>
internal sealed record IssueSocketTicketRequest(string? Path) : IIssue<IssueSocketTicketResponse>;
