using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Updates board-level automation settings such as auto-move and the agent limit (issue 5524; desk, full human/agent parity).</summary>
/// <param name="bindings">The board bindings writer.</param>
/// <param name="callers">The caller.</param>
[AwCommand]
internal sealed class SetBoardSettingsService(BoardBindings bindings, ICallerContextAccessor callers)
    : IService<SetBoardSettingsRequest, BoardSettingsResponse>
{
    public async ValueTask<Result<BoardSettingsResponse>> Handle(SetBoardSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if ((request.AutoMergeProven.HasValue || request.ClosePolicy is not null || request.ProofRunner is not null || request.NewColumn is not null)
            && OwnerCaller.RefusalUnlessOwner(callers, "changing board proof settings") is { } refusal)
        {
            return refusal;
        }

        var caller = BoardCardCalls.Caller(callers, "SetBoardSettings");
        return caller.IsError
            ? caller.Error
            : await bindings.SetAutoMove(request, cancellationToken).ConfigureAwait(false);
    }
}
