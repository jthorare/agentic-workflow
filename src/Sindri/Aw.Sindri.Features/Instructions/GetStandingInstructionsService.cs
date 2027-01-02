using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Instructions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Instructions;

/// <summary>Reads the texts. Any caller may: they are what Sindri sends every agent anyway.</summary>
[AwQuery]
internal sealed class GetStandingInstructionsService(IViewReader views, IStandingInstructions store) : IService<GetStandingInstructionsRequest, GetStandingInstructionsResponse>
{
    public async ValueTask<Result<GetStandingInstructionsResponse>> Handle(GetStandingInstructionsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        BoardId? board = null;
        if (request.Board is { } named)
        {
            if (!BoardId.TryFrom(named, out var id))
            {
                return SindriErrors.InvalidInput.With($"'{named}' is not a board id");
            }

            var found = await views.Get<BoardRow>(ViewNames.Boards, id.Value, cancellationToken).ConfigureAwait(false);
            if (found.IsError)
            {
                return found.Error;
            }

            if (found.Value is null)
            {
                return SindriErrors.BoardNotFound.With($"No board {named} (sindri board list shows them)");
            }

            board = id;
        }

        var read = await store.Read(board, cancellationToken).ConfigureAwait(false);
        return read.IsError
            ? read.Error
            : new GetStandingInstructionsResponse(
                read.Value.All,
                read.Value.Board,
                StandingTexts.Sha256(read.Value.All),
                StandingTexts.Sha256(read.Value.Board));
    }
}
