using Aw.Kernel.Services;
using Aw.Sindri.Features.AttachArtifact;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/artifacts/attach (control plane hardening PR 6): the owner or a workflow posts sanitized visual proofs to a pull request; a session gets SND-AUTH-002.</summary>
internal static class AttachArtifactEndpoint
{
    internal static RouteGroupBuilder MapAttachArtifact(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/artifacts/attach", static async (AttachArtifactRequest body, IService<AttachArtifactRequest, AttachArtifactResponse> service, CancellationToken ct)
            => (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
