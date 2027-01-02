using Aw.Kernel.Services;
using Aw.Sindri.Features.RecordReviewReceipt;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/reviews/receipts (issue 5222, position 03): a Sindri-launched reviewer records its review of a pull request's current diff.</summary>
internal static class RecordReviewReceiptEndpoint
{
    internal static RouteGroupBuilder MapRecordReviewReceipt(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/reviews/receipts", static async (RecordReviewReceiptRequest body, IService<RecordReviewReceiptRequest, RecordReviewReceiptResponse> service, CancellationToken ct)
            => (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Reviews.Http.RecordReviewReceiptRequest, Contracts.Reviews.Http.RecordReviewReceiptResponse>();
        return group;
    }
}
