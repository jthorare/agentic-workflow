using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Issues a socket ticket to the calling device, and to nobody else: the owner at the host and an agent session open sockets on Sindri's own port.</summary>
/// <param name="tickets">The open tickets.</param>
/// <param name="callers">Names the calling device.</param>
internal sealed class IssueSocketTicketService(RemoteTickets tickets, ICallerContextAccessor callers) : IService<IssueSocketTicketRequest, IssueSocketTicketResponse>
{
    private const int MaxPath = 512;

    /// <inheritdoc/>
    public ValueTask<Result<IssueSocketTicketResponse>> Handle(IssueSocketTicketRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current?.RemoteDevice is not { } device)
        {
            return new(SindriErrors.AuthRefused.With("A socket ticket is for a paired device on the remote port"));
        }

        if (request.Path is not { Length: > 1 and <= MaxPath } path || path[0] != '/' || path.Contains('?', StringComparison.Ordinal))
        {
            return new(SindriErrors.InvalidInput.With("'path' is the path of the socket to open, without a query ('/sindri/sessions/<provider>/<id>/terminal')"));
        }

        var (ticket, expires) = tickets.Issue(device, path);
        return new(new IssueSocketTicketResponse(ticket, expires));
    }
}
