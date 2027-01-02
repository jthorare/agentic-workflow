using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary><see cref="ICardLaunchNames"/> over the launches the board read shows (<see cref="CardLaunches"/>).</summary>
[AwService(AwServiceLifetime.Scoped, typeof(ICardLaunchNames))]
internal sealed class CardLaunchNames(IBoardViewReader views, TimeProvider clock) : ICardLaunchNames
{
    public async ValueTask<Result<IReadOnlySet<string>>> Of(IReadOnlyList<BoardCardRow> cards, CancellationToken cancellationToken)
    {
        var read = await CardLaunches.Read(views, cards, (null, null), clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error : Results.Success(read.Value.Claimed);
    }
}
