using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Types one message of the owner into the Mate's terminal, at most once (issue 5668). The receipt is saved before the first key, so a repeat of the id never types again,
/// also after Sindri stopped in between: it answers what is known, and "uncertain" when nothing is. A message for another conversation than the Mate's current one is refused.
/// </summary>
internal sealed class MessageMateService(MateSeats seats, IMateTerminal terminal, IMateReceiptStore receipts, ICallerContextAccessor callers) : IService<MessageMateRequest, MessageMateResponse>
{
    private const int TextMax = 4000;
    private static readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public async ValueTask<Result<MessageMateResponse>> Handle(MessageMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (MateChatCaller.Refusal(callers) is { } refused)
        {
            return refused;
        }

        if (IsCommand(request.Text))
        {
            return SindriErrors.InvalidInput.With("commands that start with / or ! only work in the terminal; nothing was typed");
        }

        if (!MateMessageId.TryFrom(request.Message, out var message) || !IsOneLine(request.Text) || string.IsNullOrEmpty(request.Conversation))
        {
            return SindriErrors.InvalidInput.With($"a message to the Mate needs a lower-case UUID version 7, the conversation, and one line of 1 to {TextMax} characters without control characters");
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

    // why: "/clear" would end the conversation, and "!" runs a shell command. An invisible character before it may get lost on the way
    private static bool IsCommand(string? text)
    {
        var first = (text ?? string.Empty).FirstOrDefault(static c => !char.IsWhiteSpace(c) && !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format);
        return first is '/' or '!';
    }

    // why: only as the first key in an empty box, so a space before it makes it text
    private static bool OpensHelp(MateAgent seat, string text) => text.StartsWith('?') && string.Equals(seat.Session.Ref.Provider.Value, "claude-code", StringComparison.Ordinal);

    private static bool IsOneLine(string? text) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= TextMax && !text.Any(static c => char.IsControl(c) || c is '\u2028' or '\u2029');

    private async ValueTask<Result<MessageMateResponse>> Once(MateMessageId message, MessageMateRequest request, CancellationToken cancellationToken)
    {
        var loaded = receipts.Load();
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        var fresh = new MateReceipt(message, MateReceipt.FingerprintOf(message, request.Text), Outcome: null);
        if (loaded.Value.Find(message) is { } earlier)
        {
            return string.Equals(earlier.Fingerprint, fresh.Fingerprint, StringComparison.Ordinal)
                ? new MessageMateResponse(message, Word(earlier.Outcome))
                : SindriErrors.MateMessageRefused.With("this id was used for another text; nothing was typed");
        }

        if (loaded.Value.IsTooOld(message))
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

        return OpensHelp(seat, request.Text)
            ? SindriErrors.InvalidInput.With("a ? at the start opens Claude Code's help; nothing was typed (fix: start with a word)")
            : await Type(seat, request.Text, loaded.Value, fresh).ConfigureAwait(false);
    }

    private async ValueTask<Result<MessageMateResponse>> Type(MateAgent seat, string text, MateReceipts before, MateReceipt fresh)
    {
        var open = before.With(fresh);
        var saved = receipts.Save(open);
        if (saved.IsError)
        {
            return saved.Error;
        }

        // why: a caller that goes away must not stop the typing between the text and Enter
        var send = await terminal.Send(seat.Target, text, CancellationToken.None).ConfigureAwait(false);
        if (send is MateSend.Refused or MateSend.Asking or MateSend.Starting or MateSend.Draft or MateSend.NoLetters)
        {
            _ = receipts.Save(before);   // nothing was typed, so the id stays free; when this fails, a repeat is "uncertain", never a second time typed
            return NothingTyped(send);
        }

        _ = receipts.Save(open.With(fresh with { Outcome = send }));   // when this fails, a repeat is "uncertain"
        return new MessageMateResponse(fresh.Message, Word(send));
    }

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

    private static string Word(MateSend? outcome)
    {
        var typed = outcome == MateSend.Sent ? "sent" : "uncertain";
        return outcome == MateSend.Delivered ? "delivered" : typed;
    }
}
