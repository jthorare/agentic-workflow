using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A history that keeps nothing.</summary>
internal sealed class NoHistory : ICardWakeHistory
{
    public ValueTask<Result<Unit>> Record(CardWake wake, CancellationToken cancellationToken) => ValueTask.FromResult<Result<Unit>>(Unit.Value);

    public ValueTask<Result<Unit>> RecordStop(BoardCardId card, string launch, string run, CancellationToken cancellationToken) => ValueTask.FromResult<Result<Unit>>(Unit.Value);
}
