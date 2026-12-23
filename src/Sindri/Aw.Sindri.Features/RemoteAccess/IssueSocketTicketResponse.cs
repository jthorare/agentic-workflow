namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>A socket ticket.</summary>
/// <param name="Ticket">The ticket: the page offers 'sindri.ticket.&lt;ticket&gt;' as a WebSocket subprotocol beside 'sindri'.</param>
/// <param name="ExpiresAt">When it stops working, 30 seconds after it was issued.</param>
internal sealed record IssueSocketTicketResponse(string Ticket, DateTimeOffset ExpiresAt);
