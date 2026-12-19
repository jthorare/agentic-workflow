namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /app/ticket.</summary>
/// <param name="Path">The path of the socket the page will open.</param>
internal sealed record SocketTicketBody(string? Path);
