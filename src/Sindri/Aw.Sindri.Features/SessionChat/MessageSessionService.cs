using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.TerminalDelivery;

namespace Aw.Sindri.Features.SessionChat;

/// <summary>
/// Types one message of the owner into a session's terminal, at most once (issue 7040), with the Mate's chat's rules for the text and the receipt (<see cref="ChatOnce"/>).
/// A message for another conversation than the session's current one is refused.
/// </summary>
internal sealed class MessageSessionService(SessionSeats seats, ISessionTyping typing, ISessionReceiptStore receipts, ICallerContextAccessor callers)
    : IService<MessageSessionRequest, MessageSessionResponse>
{
    private static readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public async ValueTask<Result<MessageSessionResponse>> Handle(MessageSessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (SessionChatCaller.Refusal(callers) is { } refused)
        {
            return refused;
        }

        if (ChatText.IsCommand(request.Text))
        {
            return SindriErrors.InvalidInput.With("commands that start with / or ! only work in the terminal; nothing was typed");
        }

        if (ChatText.EndsAgent(request.Text))
        {
            return SindriErrors.InvalidInput.With(ChatText.Ending);
        }

        if (!MateMessageId.TryFrom(request.Message, out var message) || !ChatText.IsOneLine(request.Text) || string.IsNullOrEmpty(request.Conversation))
        {
            return SindriErrors.InvalidInput.With($"a message needs a lower-case UUID version 7, the conversation, and one line of 1 to {ChatText.Max} characters without control characters");
        }

        await _oneAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Once(message, request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _oneAtATime.Release();
        }
    }

    private async ValueTask<Result<MessageSessionResponse>> Once(MateMessageId message, MessageSessionRequest request, CancellationToken cancellationToken)
    {
        // why: the session is part of what an id stands for, so an id used for one session never answers for another
        var looked = ChatOnce.Look(receipts, message, request.Ref + "\n" + request.Text);
        if (looked.IsError)
        {
            return looked.Error;
        }

        var known = looked.Value;
        if (known.Reused)
        {
            return SindriErrors.SessionMessageRefused.With("this id was used for another message; nothing was typed");
        }

        if (known.Answer is { } answer)
        {
            return new MessageSessionResponse(message, answer);
        }

        return known.TooOld
            ? SindriErrors.SessionMessageRefused.With("this id is older than every message Sindri remembers; nothing was typed now, but Sindri can't tell about earlier (fix: look at the conversation, then send it as a new message)")
            : await Checked(request, known, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<MessageSessionResponse>> Checked(MessageSessionRequest request, ChatKnown known, CancellationToken cancellationToken)
    {
        var found = seats.Find(request.Ref);
        if (found.IsError)
        {
            return found.Error;
        }

        var seat = found.Value;
        if (!seats.HasChat(seat) || !await seats.CanType(seat, cancellationToken).ConfigureAwait(false))
        {
            return SindriErrors.SessionCannotSend.With("it has ended, has no chat, or runs outside Sindri's own tmux server; nothing was typed (fix: use its terminal)");
        }

        if (!string.Equals(seat.Conversation, request.Conversation, StringComparison.Ordinal))
        {
            return SindriErrors.SessionConversationChanged.With("this message was written for the conversation before; nothing was typed");
        }

        // why: a question the screen check doesn't know would get the Enter
        if (seat.Session.State == SessionState.Asking)
        {
            return NothingTyped(MateSend.Asking);
        }

        return ChatAgents.OpensHelp(request.Ref, request.Text)
            ? SindriErrors.InvalidInput.With("a ? at the start opens Claude Code's help; nothing was typed (fix: start with a word)")
            : await Type(seat.Session, request.Ref.Provider.Value, request.Text, known).ConfigureAwait(false);
    }

    private async ValueTask<Result<MessageSessionResponse>> Type(ObservedSession session, string provider, string text, ChatKnown known)
    {
        // why: a caller that goes away must not stop the typing between the text and Enter
        var typed = await ChatOnce.Type(receipts, known,
            () => typing.Send(new TypingTarget(SessionSeats.OwnSession(session)!, session.Pid, session.StartTicks, string.Equals(provider, "codex", StringComparison.Ordinal)), text, CancellationToken.None)).ConfigureAwait(false);   // why: CanType has seen the name
        if (typed.IsError)
        {
            return typed.Error;
        }

        if (!ChatOnce.TypedNothing(typed.Value))
        {
            return new MessageSessionResponse(known.Fresh.Message, ChatOnce.Word(typed.Value));
        }

        return NothingTyped(typed.Value);
    }

    private static Error NothingTyped(MateSend send)
    {
        if (send == MateSend.Asking)
        {
            return SindriErrors.SessionAsking.With("nothing was typed (fix: answer in its terminal)");
        }

        if (send is MateSend.Draft or MateSend.NoLetters)
        {
            var (error, sent) = send == MateSend.Draft ? (SindriErrors.SessionDraft, CardReplySend.Draft) : (SindriErrors.SessionNoLetters, CardReplySend.NoLetters);
            // why: Reason has a sentence for both of these results
            return error.With(CardReplyRefusals.Reason(sent)!);
        }

        return send == MateSend.Unreadable
            ? SindriErrors.SessionScreenUnreadable.With("Nothing was sent. Try again.")
            : SindriErrors.SessionCannotSend.With("its terminal takes no input, or the agent was just replaced; nothing was typed (fix: try again)");
    }
}
