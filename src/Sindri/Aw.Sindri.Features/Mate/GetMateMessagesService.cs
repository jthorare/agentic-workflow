using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Reads the Mate's conversation for the owner.</summary>
internal sealed class GetMateMessagesService(MateSeats seats, IMateTranscript transcript, ICallerContextAccessor callers) : IService<GetMateMessagesRequest, GetMateMessagesResponse>
{
    public ValueTask<Result<GetMateMessagesResponse>> Handle(GetMateMessagesRequest request, CancellationToken cancellationToken) => throw new NotSupportedException($"{seats} {transcript} {callers}");
}
