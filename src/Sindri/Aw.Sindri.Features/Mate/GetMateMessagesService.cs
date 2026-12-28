using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Chat;

namespace Aw.Sindri.Features.Mate;

/// <summary>Reads the Mate's conversation for the owner (issue 5668), from the agent's own transcript. It starts nothing and saves nothing.</summary>
internal sealed class GetMateMessagesService(MateSeats seats, IMateTranscript transcript, ICallerContextAccessor callers) : IService<GetMateMessagesRequest, GetMateMessagesResponse>
{
    public async ValueTask<Result<GetMateMessagesResponse>> Handle(GetMateMessagesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (MateChatCaller.Refusal(callers) is { } refused)
        {
            return refused;
        }

        if (ChatPage.Shape(request.After, request.Conversation, request.Before) is { } shape)
        {
            return shape;
        }

        if (await seats.Now(cancellationToken).ConfigureAwait(false) is not { } seat)
        {
            if (request.Before is not null)
            {
                return SindriErrors.MateChatUnavailable.With("there is no conversation to read older messages of");
            }

            return new GetMateMessagesResponse(Conversation: null, ChatPage.Doing(SessionState.Unknown), [], Earlier: false, More: false, Continues: false);
        }

        // why: a place belongs to one transcript file; in another one it would hide messages
        var continues = MateConversation.SameTranscript(request.Conversation, seat.Conversation);
        var read = await Part(request, seat.Session.Ref.Id.Value, continues, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var part = read.Value;
        var said = ChatPage.Messages(part.Lines.Where(static l => l is not { Yours: true, Text: MateSession.WatchTask or MateSession.WatchAgainTask }), "mate");
        return new GetMateMessagesResponse(seat.Conversation, ChatPage.Doing(seat.Session.State), said, part.Earlier, part.More, continues)
        {
            Before = ChatPage.Before(part, said.Count),
        };
    }

    // why: never the newest messages in place of older ones, so a place that can't be used is refused
    private async ValueTask<Result<MateTranscript>> Part(GetMateMessagesRequest request, string session, bool continues, CancellationToken cancellationToken)
    {
        if (request.Before is not { } before)
        {
            return await transcript.Read(session, continues ? request.After : null, ChatPage.Most, cancellationToken).ConfigureAwait(false) ?? new MateTranscript([], Earlier: false, More: false);
        }

        if (!continues)
        {
            return SindriErrors.MateConversationChanged.With("ask again without 'before'");
        }

        return await transcript.ReadBefore(session, before, ChatPage.Most, cancellationToken).ConfigureAwait(false) is { } older
            ? older
            : SindriErrors.MatePlaceRefused.With("ask again without 'before'");
    }
}
