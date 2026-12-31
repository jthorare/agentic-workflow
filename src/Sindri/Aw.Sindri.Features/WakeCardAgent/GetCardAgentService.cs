using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>Reads a card's seat (issue 6030; docs/teams/linux/seams.md section 2). It starts nothing.</summary>
internal sealed class GetCardAgentService(IBoardCards cards, ICardSeats seats) : IService<GetCardAgentRequest, CardAgentSeat>
{
    public async ValueTask<Result<CardAgentSeat>> Handle(GetCardAgentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!BoardCardId.TryFrom(request.Card?.Trim() ?? string.Empty, out var card))
        {
            return SindriErrors.InvalidInput.With("that is not a card id (sindri board show <board> --json lists a board's cards)");
        }

        var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        return read.Value is { } detail ? await seats.Read(detail, cancellationToken).ConfigureAwait(false) : SindriErrors.CardNotFound.With($"No card {card.Value}");
    }
}
