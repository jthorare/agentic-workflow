using Aw.Kernel;
using Aw.Kernel.Services;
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

        if (await seats.Now(cancellationToken).ConfigureAwait(false) is not { } seat)
        {
            return new GetMateMessagesResponse(Conversation: null, Doing(SessionState.Unknown), [], Earlier: false, More: false, Continues: false);
        }

        // why: a place belongs to one transcript file; in another one it would hide messages
        var continues = MateConversation.SameTranscript(request.Conversation, seat.Conversation);
        var after = continues ? request.After : null;
        var part = await transcript.Read(seat.Session.Ref.Id.Value, after, Most, cancellationToken).ConfigureAwait(false) ?? new MateTranscript([], Earlier: false, More: false);
        return new GetMateMessagesResponse(seat.Conversation, Doing(seat.Session.State),
            [.. part.Lines.Where(static l => l is not { Yours: true, Text: MateSession.WatchTask or MateSession.WatchAgainTask }).Select(Message)], part.Earlier, part.More, continues);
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
