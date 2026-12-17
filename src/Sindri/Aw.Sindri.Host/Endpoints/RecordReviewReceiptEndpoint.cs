using Aw.Kernel.Services;
using Aw.Sindri.Features.RecordReviewReceipt;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/reviews/receipts (issue 5222, position 03): a Sindri-launched reviewer records its review of a pull request's current diff.</summary>
internal static class RecordReviewReceiptEndpoint
{
    internal static RouteGroupBuilder MapRecordReviewReceipt(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/reviews/receipts", static async (RecordReviewReceiptRequest body, HttpRequest http, IService<RecordReviewReceiptRequest, RecordReviewReceiptResponse> service, CancellationToken ct)
            => (await service.Handle(body with { Secret = Secret(http) }, ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    // why: the secret travels only in the header, never in the body, so it never lands in a request log or the record
    private static Core.Launches.LaunchSecret? Secret(HttpRequest http) =>
        http.Headers[SindriHeaders.LaunchSecret].ToString() is { Length: > 0 } value ? new Core.Launches.LaunchSecret(value) : null;
}
