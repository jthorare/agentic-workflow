using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.MoveReadPointer;

/// <summary>
/// Moves one conversation's local read pointer (messages spec §8.2): 'e' in Unread sets it to the ts, 'u' marks unread from the ts. Its only port is
/// messages.db, so it sends nothing to Slack and writes no Home event (§6.5, W9's local half).
/// </summary>
/// <param name="store">messages.db.</param>
internal sealed class MoveReadPointerService(IMessagesStore store) : IService<MoveReadPointerRequest, MoveReadPointerResponse>
{
    public async ValueTask<Result<MoveReadPointerResponse>> Handle(MoveReadPointerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Move == ReadPointerMove.Unread)
        {
            var unread = await store.MarkUnreadFrom(request.Conversation, request.Ts, cancellationToken).ConfigureAwait(false);
            return unread.IsError ? unread.Error : Results.Success(new MoveReadPointerResponse(request.Conversation, unread.Value));
        }

        var read = await store.SetReadPointers([new ReadMark(request.Conversation, request.Ts)], cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error : Results.Success(new MoveReadPointerResponse(request.Conversation, request.Ts));
    }
}
