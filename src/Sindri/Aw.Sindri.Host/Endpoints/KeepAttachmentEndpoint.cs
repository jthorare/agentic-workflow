using Aw.Kernel.Services;
using Aw.Sindri.Features.KeepAttachment;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/attachments (issue 6083): a person gives an agent a file, from the app at this computer. Closed to a paired device.</summary>
internal static class KeepAttachmentEndpoint
{
    internal static RouteGroupBuilder MapKeepAttachment(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/attachments", static async (KeepAttachmentRequest body, IService<KeepAttachmentRequest, KeepAttachmentResponse> service, CancellationToken ct)
            => (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.KeepCardPictureBody, Contracts.Boards.CardPictureKeptView>();
        return group;
    }
}
