using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.SessionChat;

/// <summary>Reads a session's conversation for the owner (issue 7040), from the agent's own transcript. It starts nothing and saves nothing.</summary>
internal sealed class GetSessionMessagesService(SessionSeats seats, IMateTranscript transcript, ICallerContextAccessor callers) : IService<GetSessionMessagesRequest, GetSessionMessagesResponse>
{
    public async ValueTask<Result<GetSessionMessagesResponse>> Handle(GetSessionMessagesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (SessionChatCaller.Refusal(callers) is { } refused)
        {
            return refused;
        }

        if (ChatPage.Shape(request.After, request.Conversation, request.Before) is { } shape)
        {
            return shape;
        }

        var found = seats.Find(request.Ref);
        if (found.IsError)
        {
            return found.Error;
        }

        var seat = found.Value;
        if (!seats.HasChat(seat))
        {
            return request.Before is null ? NoChat(seat) : SindriErrors.SessionPlaceRefused.With("there is no conversation to read older messages of");
        }

        var canSend = await seats.CanType(seat, cancellationToken).ConfigureAwait(false);
        return request.Before is { } before
            ? await Older(request, seat, before, canSend, cancellationToken).ConfigureAwait(false)
            : await Newer(request, seat, canSend, cancellationToken).ConfigureAwait(false);
    }

    private static string Doing(SessionSeat seat) => seat.Ended ? "ended" : ChatAgents.Doing(seat.Session.State);

    private static bool IsForeign(SessionSeat seat, MateTranscript part) =>
        part.Provider is { } by && !string.Equals(by, seat.Session.Ref.Provider.Value, StringComparison.Ordinal);

    private static GetSessionMessagesResponse NoChat(SessionSeat seat) =>
        new(Conversation: null, Doing(seat), [], Earlier: false, More: false, Continues: false, CanSend: false);

    private static GetSessionMessagesResponse Answer(SessionSeat seat, MateTranscript part, bool continues, bool canSend)
    {
        var said = ChatPage.Messages(part.Lines, "agent");
        return new GetSessionMessagesResponse(seat.Conversation, Doing(seat), said, part.Earlier, part.More, continues, canSend) { Before = ChatPage.Before(part, said.Count) };
    }

    private async ValueTask<Result<GetSessionMessagesResponse>> Newer(GetSessionMessagesRequest request, SessionSeat seat, bool canSend, CancellationToken cancellationToken)
    {
        // why: a place belongs to one transcript file; in another one it would hide messages
        var continues = MateConversation.SameTranscript(request.Conversation, seat.Conversation);
        var read = await transcript.Read(seat.Session.Ref.Id.Value, continues ? request.After : null, ChatPage.Most, cancellationToken).ConfigureAwait(false);
        return read is null || IsForeign(seat, read) ? NoChat(seat) : Answer(seat, read, continues, canSend);
    }

    // why: never the newest messages in place of older ones, so a place that can't be used is refused
    private async ValueTask<Result<GetSessionMessagesResponse>> Older(GetSessionMessagesRequest request, SessionSeat seat, long before, bool canSend, CancellationToken cancellationToken)
    {
        if (!MateConversation.SameTranscript(request.Conversation, seat.Conversation))
        {
            return SindriErrors.SessionConversationChanged.With("ask again without 'before'");
        }

        return await transcript.ReadBefore(seat.Session.Ref.Id.Value, before, ChatPage.Most, cancellationToken).ConfigureAwait(false) is { } older && !IsForeign(seat, older)
            ? Answer(seat, older, continues: true, canSend)
            : SindriErrors.SessionPlaceRefused.With("ask again without 'before'");
    }
}
