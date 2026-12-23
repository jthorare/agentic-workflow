using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Types one message of the owner into the Mate's terminal.</summary>
internal sealed class MessageMateService(MateSeats seats, IMateTerminal terminal, IMateReceiptStore receipts, ICallerContextAccessor callers) : IService<MessageMateRequest, MessageMateResponse>
{
    public ValueTask<Result<MessageMateResponse>> Handle(MessageMateRequest request, CancellationToken cancellationToken) => throw new NotSupportedException($"{seats} {terminal} {receipts} {callers}");
}
