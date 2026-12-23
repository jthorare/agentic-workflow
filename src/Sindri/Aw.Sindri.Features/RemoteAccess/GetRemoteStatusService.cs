using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Answers 'sindri remote status'. The device list names the owner's devices, so a paired device and an agent session Sindri launched don't get it.</summary>
/// <param name="reader">Builds the status.</param>
/// <param name="callers">The current caller.</param>
internal sealed class GetRemoteStatusService(RemoteStatusReader reader, ICallerContextAccessor callers) : IService<GetRemoteStatusRequest, RemoteStatusResponse>
{
    public async ValueTask<Result<RemoteStatusResponse>> Handle(GetRemoteStatusRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // why: the answer names every device and how to connect, and a client reads it over the owner's ssh login; it holds no code or token, so an agent session may read it too
        return OwnerCaller.Refusal(callers, "Reading remote access") is { } refused ? refused : await reader.Read(cancellationToken).ConfigureAwait(false);
    }
}
