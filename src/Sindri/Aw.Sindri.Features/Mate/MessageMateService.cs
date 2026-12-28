using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Types one message of the owner into the Mate's terminal, at most once (issue 5668). The receipt is saved before the first key, so a repeat of the id never types again,
/// also after Sindri stopped in between: it answers what is known, and "uncertain" when nothing is. A message for another conversation than the Mate's current one is refused.
/// </summary>
internal sealed class MessageMateService(MateSeats seats, IMateTerminal terminal, IMateReceiptStore receipts, ICallerContextAccessor callers) : IService<MessageMateRequest, MessageMateResponse>
{
    private static readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public async ValueTask<Result<MessageMateResponse>> Handle(MessageMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (MateChatCaller.Refusal(callers) is { } refused)
        {
            return refused;
        }

        if (ChatText.IsCommand(request.Text))
        {
            return SindriErrors.InvalidInput.With("commands that start with / or ! only work in the terminal; nothing was typed");
        }

        if (!MateMessageId.TryFrom(request.Message, out var message) || !ChatText.IsOneLine(request.Text) || string.IsNullOrEmpty(request.Conversation))
        {
            return SindriErrors.InvalidInput.With($"a message to the Mate needs a lower-case UUID version 7, the conversation, and one line of 1 to {ChatText.Max} characters without control characters");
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

    private async ValueTask<Result<MessageMateResponse>> Once(MateMessageId message, MessageMateRequest request, CancellationToken cancellationToken)
    {
        var looked = ChatOnce.Look(receipts, message, request.Text);
        if (looked.IsError)
        {
            return looked.Error;
        }

        var known = looked.Value;
        if (known.Reused)
        {
            return SindriErrors.MateMessageRefused.With("this id was used for another text; nothing was typed");
        }

        if (known.Answer is { } answer)
        {
            return Answer(message, answer);
        }

        if (known.TooOld)
        {
            return SindriErrors.MateMessageRefused.With("this id is older than every message Sindri remembers; nothing was typed now, but Sindri can't tell about earlier (fix: look at the conversation, then send it as a new message; when that is refused too, set the sender's clock)");
        }

        if (await seats.Fresh(cancellationToken).ConfigureAwait(false) is not { } seat)
        {
            return SindriErrors.MateChatUnavailable.With("nothing was typed (fix: sindri mate status)");
        }

        if (!string.Equals(seat.Conversation, request.Conversation, StringComparison.Ordinal))
        {
            return SindriErrors.MateConversationChanged.With("this message was written for the conversation before; nothing was typed");
        }

        return ChatAgents.OpensHelp(seat.Session.Ref, request.Text)
            ? SindriErrors.InvalidInput.With("a ? at the start opens Claude Code's help; nothing was typed (fix: start with a word)")
            : await Type(seat, request.Text, known).ConfigureAwait(false);
    }

    private async ValueTask<Result<MessageMateResponse>> Type(MateAgent seat, string text, ChatKnown known)
    {
        // why: a caller that goes away must not stop the typing between the text and Enter
        var typed = await ChatOnce.Type(receipts, known, () => terminal.Send(seat.Target, text, CancellationToken.None)).ConfigureAwait(false);
        if (typed.IsError)
        {
            return typed.Error;
        }

        return ChatOnce.TypedNothing(typed.Value) ? NothingTyped(typed.Value) : Answer(known.Fresh.Message, ChatOnce.Word(typed.Value));
    }

    // why: the receipt stays, so a repeat of the id reads the same sentence and types nothing
    private static Result<MessageMateResponse> Answer(MateMessageId message, string word) =>
        string.Equals(word, ChatOnce.NotEntered, StringComparison.Ordinal)
            ? SindriErrors.WakeNotEntered.With("Your text stands in the Mate's input box. Sindri did not press Enter, because it can't tell the box from a question. Open the Mate's terminal and press Enter yourself.")
            : new MessageMateResponse(message, word);

    private static Error NothingTyped(MateSend send)
    {
        if (send == MateSend.Asking)
        {
            return SindriErrors.MateAsking.With("nothing was typed (fix: answer in the Mate's terminal)");
        }

        if (send == MateSend.Starting)
        {
            return SindriErrors.MateChatUnavailable.With("the Mate hasn't reported its start yet; nothing was typed (fix: open the Mate's terminal and see what it is waiting for)");
        }

        if (MatePromptRefusals.Of(send) is { } prompt)
        {
            return prompt;
        }

        return SindriErrors.MateChatUnavailable.With("its terminal takes no input, or the Mate was just replaced; nothing was typed (fix: try again)");
    }
}
