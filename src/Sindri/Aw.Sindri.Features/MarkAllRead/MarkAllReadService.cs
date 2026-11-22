using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.MarkAllRead;

/// <summary>
/// Mark all read and its Undo (messages spec §8.2): sets every given pointer in one transaction, or none when a conversation is unknown (SND-MSG-011). The
/// Undo carries the pointers as they stood before, so both directions are the same write. Sends nothing to Slack and writes no Home event.
/// </summary>
/// <param name="store">messages.db.</param>
internal sealed class MarkAllReadService(IMessagesStore store) : IService<MarkAllReadRequest, MarkAllReadResponse>
{
    public async ValueTask<Result<MarkAllReadResponse>> Handle(MarkAllReadRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var marks = request.Conversations.Select(static p => new ReadMark(p.Conversation, p.Ts)).ToList();
        var moved = await store.SetReadPointers(marks, cancellationToken).ConfigureAwait(false);
        return moved.IsError ? moved.Error : Results.Success(new MarkAllReadResponse(moved.Value));
    }
}
