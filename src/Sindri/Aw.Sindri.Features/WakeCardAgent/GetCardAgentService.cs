using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>Not built yet (issue 6030): an empty seat would claim that no agent works on the card, so the read is refused.</summary>
internal sealed class GetCardAgentService : IService<GetCardAgentRequest, CardAgentSeat>
{
    public ValueTask<Result<CardAgentSeat>> Handle(GetCardAgentRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<CardAgentSeat>>(SindriErrors.WakeNotBuilt.With("Reading a card's seat is not built yet"));
}
