using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Pauses, resumes or disables a board column-to-workflow binding (issue 5524; desk, full human/agent parity).</summary>
/// <param name="bindings">The board bindings writer.</param>
/// <param name="callers">The caller.</param>
[AwCommand]
internal sealed class SetBoardBindingStateService(BoardBindings bindings, ICallerContextAccessor callers)
    : IService<SetBoardBindingStateRequest, BoardBindingResponse>
{
    public async ValueTask<Result<BoardBindingResponse>> Handle(SetBoardBindingStateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "SetBoardBindingState");
        return caller.IsError
            ? caller.Error
            : await bindings.SetState(request, cancellationToken).ConfigureAwait(false);
    }
}
