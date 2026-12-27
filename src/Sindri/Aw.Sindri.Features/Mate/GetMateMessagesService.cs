using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>Reads the Mate's conversation for the owner (issue 5668), from the agent's own transcript. It starts nothing and saves nothing.</summary>
internal sealed class GetMateMessagesService(MateSeats seats, IMateTranscript transcript, ICallerContextAccessor callers) : IService<GetMateMessagesRequest, GetMateMessagesResponse>
{
    private const int Most = 50;
    private const int MaxCharacters = 20_000;

    public async ValueTask<Result<GetMateMessagesResponse>> Handle(GetMateMessagesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (MateChatCaller.Refusal(callers) is { } refused)
        {
            return refused;
        }

        if (request is { Before: not null } and ({ After: not null } or { Conversation: null }))
        {
            return SindriErrors.InvalidInput.With("'before' needs 'conversation' and comes without 'after'");
        }

        if (await seats.Now(cancellationToken).ConfigureAwait(false) is not { } seat)
        {
            if (request.Before is not null)
            {
                return SindriErrors.MateChatUnavailable.With("there is no conversation to read older messages of");
            }

            return new GetMateMessagesResponse(Conversation: null, Doing(SessionState.Unknown), [], Earlier: false, More: false, Continues: false);
        }

        // why: a place belongs to one transcript file; in another one it would hide messages
        var continues = MateConversation.SameTranscript(request.Conversation, seat.Conversation);
        var read = await Part(request, seat.Session.Ref.Id.Value, continues, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var part = read.Value;
        List<MateMessage> said = [.. part.Lines.Where(static l => l is not { Yours: true, Text: MateSession.WatchTask or MateSession.WatchAgainTask }).Select(Message)];
        return new GetMateMessagesResponse(seat.Conversation, Doing(seat.Session.State), said, part.Earlier, part.More, continues)
        {
            // why: without a message the caller has no seq to go on from (issue 6936)
            Before = part.Before ?? (part is { Earlier: true, Lines: [var first, ..] } && said.Count == 0 ? first.Seq : null),
        };
    }

    // why: never the newest messages in place of older ones, so a place that can't be used is refused
    private async ValueTask<Result<MateTranscript>> Part(GetMateMessagesRequest request, string session, bool continues, CancellationToken cancellationToken)
    {
        if (request.Before is not { } before)
        {
            return await transcript.Read(session, continues ? request.After : null, Most, cancellationToken).ConfigureAwait(false) ?? new MateTranscript([], Earlier: false, More: false);
        }

        if (!continues)
        {
            return SindriErrors.MateConversationChanged.With("ask again without 'before'");
        }

        return await transcript.ReadBefore(session, before, Most, cancellationToken).ConfigureAwait(false) is { } older
            ? older
            : SindriErrors.MatePlaceRefused.With("ask again without 'before'");
    }

    // why: a question stands at the end, so a longer text loses its start
    private static MateMessage Message(MateLine line)
    {
        var from = Math.Max(0, line.Text.Length - MaxCharacters);
        if (from > 0 && char.IsLowSurrogate(line.Text[from]))
        {
            from++;
        }

        return new MateMessage(line.Seq, line.Yours ? "you" : "mate", line.At, line.Text[from..], Cut: from > 0);
    }

    private static string Doing(SessionState state) => state switch
    {
        SessionState.Running => "working",
        SessionState.Asking => "asking",
        SessionState.Idle => "idle",
        SessionState.Unknown => "unknown",
        _ => "unknown",
    };
}
