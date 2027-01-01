using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Lists the agents a new card of a board can start with (issue 7014): what an opened card without an agent offers. It starts nothing.</summary>
/// <param name="views">The boards.</param>
/// <param name="catalog">The agents Sindri knows.</param>
/// <param name="checks">Whether an agent can start on this computer.</param>
/// <param name="callers">The caller; a read needs one.</param>
/// <param name="picker">The agent a plain Start takes, and the agents this computer may use.</param>
internal sealed class ListBoardAgentsService(IViewReader views, IAgentCatalog catalog, IStartChecks checks, ICallerContextAccessor callers, AgentPicker picker)
    : IService<ListBoardAgentsRequest, ListBoardAgentsResponse>
{
    public async ValueTask<Result<ListBoardAgentsResponse>> Handle(ListBoardAgentsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("a board's agents need a caller");
        }

        if (!BoardId.TryFrom(request.Board?.Trim() ?? string.Empty, out var id))
        {
            return SindriErrors.InvalidInput.With($"'{request.Board}' is not a board id");
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, id.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError || board.Value is not { Archived: false })
        {
            return board.IsError ? board.Error : SindriErrors.BoardNotFound.With($"No board {id.Value} (sindri board list shows them)");
        }

        var picked = await CardAgents.Default(picker, cancellationToken, forRead: true).ConfigureAwait(false);
        if (picked.IsError)
        {
            return picked.Error;
        }

        var offered = await CardSeatChoices.Offered(picked.Value, catalog, checks, picker, cancellationToken).ConfigureAwait(false);
        return offered.IsError ? offered.Error : new ListBoardAgentsResponse(offered.Value);
    }
}
