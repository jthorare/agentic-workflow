using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A seat that cannot be read.</summary>
internal sealed class NoCardSeat : ICardSeats
{
    public ValueTask<Result<CardAgentSeat>> Read(BoardCardDetail card, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<CardAgentSeat>>(SindriErrors.ViewsStalled.With("no seat"));
}
