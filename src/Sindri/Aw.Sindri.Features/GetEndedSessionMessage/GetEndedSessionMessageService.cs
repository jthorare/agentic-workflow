using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.GetEndedSessionMessage;

/// <summary>What a session of the collector's recently ended list said last, from its own transcript (issue 7009). Only the owner reads it: no agent session, no Mate and no paired device.</summary>
/// <param name="snapshot">The collector's list. A session that is not in its ended part is not read.</param>
/// <param name="conversations">Reads a conversation.</param>
/// <param name="callers">The caller.</param>
internal sealed class GetEndedSessionMessageService(ISessionSnapshot snapshot, IAgentConversations conversations, ICallerContextAccessor callers) : IService<GetEndedSessionMessageRequest, GetEndedSessionMessageResponse>
{
    public async ValueTask<Result<GetEndedSessionMessageResponse>> Handle(GetEndedSessionMessageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "reading what an ended session said last") is { } refused)
        {
            return refused;
        }

        if (snapshot.Current?.RecentlyEnded.FirstOrDefault(e => e.Session.Ref.Equals(request.Ref)) is not { } ended)
        {
            return SindriErrors.SessionNotFound.With("no session with that ref ended in the last minutes");
        }

        // why: an id made of the process id names no conversation
        return ended.Session.IdKnown
            ? Said(await conversations.Read(request.Ref.Id.Value, request.Ref.Provider, cancellationToken).ConfigureAwait(false))
            : new GetEndedSessionMessageResponse(EndedMessageStates.Unrecorded);
    }

    private static GetEndedSessionMessageResponse Said(AgentConversation? conversation) =>
        conversation?.Text is { Length: > 0 } text
            ? new GetEndedSessionMessageResponse(EndedMessageStates.Said, text, text.Length > IAgentLastMessage.MaxCharacters)
            : new GetEndedSessionMessageResponse(EndedMessageStates.Missing);
}
