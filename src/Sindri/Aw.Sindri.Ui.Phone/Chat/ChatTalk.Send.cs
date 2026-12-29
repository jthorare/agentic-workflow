using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <content>Sends a message, and takes what Sindri answered.</content>
internal sealed partial class ChatTalk
{
    private async Task Deliver()
    {
        if (!CanSend || _conversation is not { } conversation)
        {
            return;
        }

        if (ChatWords.IsCommand(Draft))
        {
            Note = Subject.NoCommands;
            return;
        }

        if (!Is(_typedFor, conversation))
        {
            // why: the text was typed for the conversation before, so one tap only takes the new one
            (_typedFor, Note) = (conversation, Subject.TapAgain);
            return;
        }

        var bubble = ChatBubble.Mine(ChatBubble.NewId(_clock), ChatWords.OneLine(Draft).Trim(), _clock, Again, Forget);
        // why: -1 is before the first place, which is 0
        bubble.After = _after ?? -1;
        _lines.Hold(bubble);
        // why: only what is on its way is kept, and clearing the box saves
        bubble.Say(ChatWords.Sending);
        Draft = string.Empty;
        await Post(bubble, conversation).ConfigureAwait(true);
    }

    private Task Again(ChatBubble bubble) =>
        bubble.CanRetry && CanRetry && _conversation is { } conversation && _lines.IsOpen(bubble) ? Post(bubble, conversation) : Task.CompletedTask;

    private async Task Post(ChatBubble bubble, string conversation)
    {
        // why: Sindri typed nothing under no id, so only a line from now on can be this try
        (bubble.Id, bubble.After) = bubble.Id is { } id ? (id, bubble.After) : (ChatBubble.NewId(_clock), _after ?? -1);
        // why: read before Say, which takes the doubt away while the text is on its way
        var doubted = bubble.IsDoubtful;
        bubble.Say(ChatWords.Sending);
        Note = null;
        Tell(ref _sending, value: true, nameof(CanSend));
        Keep();
        try
        {
            var sent = await Ask(new MateMessageBody(bubble.Id, bubble.Text, conversation)).ConfigureAwait(true);
            // why: a read may have found it in the transcript while the answer was on the way
            if (_lines.IsOpen(bubble))
            {
                Settle(bubble, sent, doubted);
            }
        }
        finally
        {
            Tell(ref _sending, value: false, nameof(CanSend));
            Keep();
        }

        if (_running is not null)
        {
            // reads now, not in five seconds; unlike Shown, it keeps what counts as new
            EndReads();
            BeginReads();
        }
    }

    private async Task<Result<MateMessageResult>> Ask(MateMessageBody body)
    {
        try
        {
            return await _send(body, CancellationToken.None).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // why: it may have left the phone, so this is no answer. Thrown on, the message would say "Sending…" for good, with no retry
        catch (Exception)
        {
            return SindriUiErrors.Unreachable.With("the send failed");
        }
#pragma warning restore CA1031
    }

    private void Settle(ChatBubble bubble, Result<MateMessageResult> sent, bool doubted)
    {
        if (!sent.IsError)
        {
            var said = ChatWords.After(sent.Value.Outcome, Subject.LookThere);
            var unsure = Is(said, Subject.LookThere);
            if (unsure)
            {
                // why: the same id only gets the same answer, so a person must be able to take it away
                bubble.GiveUp(said, Subject.RetriesUncertain);
            }
            else
            {
                bubble.Say(said);
            }
        }
        else if (CardTalk.IsLost(sent.Error))
        {
            bubble.Say(Subject.Lost, canRetry: true, doubtful: true);
        }
        else if (Is(sent.Error.Code, Subject.IdTooOld ?? string.Empty))
        {
            // why: the text may have arrived, and a new id would type it a second time
            bubble.GiveUp(Subject.LookThere);
        }
        else if (doubted)
        {
            // why: this try typed nothing, the one before may have. Only the same id can't type it twice
            bubble.Say(Subject.Lost, canRetry: true, doubtful: true);
            Note = ChatWords.WhyNotThisTry(sent.Error, bubble.Text, Subject);
            _refusedTry = (bubble, Note);
        }
        else
        {
            Refuse(bubble, ChatWords.WhyNot(sent.Error, bubble.Text, Subject));
        }
    }

    // Sindri typed nothing. The text goes back into the box, unless another one stands there by now.
    private void Refuse(ChatBubble bubble, string why)
    {
        bubble.Id = null;
        if (Draft.Length > 0)
        {
            bubble.Say(why, canRetry: true);
            return;
        }

        _lines.Drop(bubble);
        (Draft, Note) = (bubble.Text, why);
    }
}
