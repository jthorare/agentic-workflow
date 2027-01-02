using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Pauses, resumes or disables a board column-to-workflow binding (issue 5524; desk). Only a person does it to a rule that pins a workflow.</summary>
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
        if (caller.IsError)
        {
            return caller.Error;
        }

        if (!OwnerCaller.IsPerson(caller.Value))
        {
            var pinned = await bindings.Pins(
                request.Board, b => string.Equals(b.Id.Value, request.BindingId, StringComparison.Ordinal), cancellationToken).ConfigureAwait(false);
            if (pinned.IsError || pinned.Value)
            {
                return pinned.IsError
                    ? pinned.Error
                    : SindriErrors.AuthRefused.With("this rule runs a workflow, so only a person pauses it or switches it on or off; "
                        + "nothing was changed (fix: ask the owner)");
            }
        }

        return await bindings.SetState(request, cancellationToken).ConfigureAwait(false);
    }
}
