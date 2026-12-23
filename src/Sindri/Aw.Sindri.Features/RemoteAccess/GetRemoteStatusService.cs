using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Answers 'sindri remote status'. A person and an unsandboxed agent session may read it; a sandboxed session and a paired device may not.</summary>
/// <param name="reader">Builds the status.</param>
/// <param name="callers">The current caller.</param>
internal sealed class GetRemoteStatusService(RemoteStatusReader reader, ICallerContextAccessor callers) : IService<GetRemoteStatusRequest, RemoteStatusResponse>
{
    public async ValueTask<Result<RemoteStatusResponse>> Handle(GetRemoteStatusRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Reading remote access") is { } refused)
        {
            return refused;
        }

        // why: the answer names every device, the ids 'revoke' takes and the ssh target; a client reads it over the owner's ssh login
        if (!UnsandboxedCaller.Proven(callers))
        {
            return SindriErrors.AuthRefused.With(
                "Sindri can't tell that this caller runs outside a sandbox, so it doesn't list the paired devices (fix: run 'sindri remote status' in your own terminal, or in an agent session that isn't sandboxed)");
        }

        return await reader.Read(cancellationToken).ConfigureAwait(false);
    }
}
