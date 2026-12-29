using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Http;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <content>Takes what a read of the transcript answered.</content>
internal sealed partial class ChatTalk
{
    // True when newer messages follow the ones it took.
    private async Task<bool> ReadOnce(CancellationToken stop)
    {
        var read = await _read(_after, _conversation, stop).ConfigureAwait(true);
        stop.ThrowIfCancellationRequested();
        // why: a line in this answer may belong to the message on its way, which can't claim it yet. The next read brings it again, and Post reads right after
        if (_sending)
        {
            return false;
        }

        if (read.IsError)
        {
            Status = read.Error.LacksRoute() ? ChatWords.OldSindri : "Couldn't read the chat: " + UntrustedText.Line(read.Error.Message);
            IsWorking = false;   // why: nobody hears it work; a question it asked may still wait
            Keep();
            return false;
        }

        var before = _after;
        Take(read.Value);
        DropStaleReason();
        Keep();
        var more = read.Value.More && _after != before;
        if (!more)
        {
            TellNews();
        }

        return more;
    }

    private void Take(MateMessagesView view)
    {
        HasChat = view.Conversation is not null;
        IsWorking = Is(view.State, "working");
        IsAsking = Is(view.State, "asking");
        if (view.Conversation is { } conversation)
        {
            (_missingSince, HasNoChat) = (null, false);
            Take(view, conversation);
            return;
        }

        _missingSince ??= _clock.GetUtcNow();
        HasNoChat = _clock.GetUtcNow() - _missingSince >= _patience;
        Status = HasNoChat ? Subject.NoChat : Subject.Waiting;
    }

    private void Take(MateMessagesView view, string conversation)
    {
        if (_conversation is not null && !Is(_conversation, conversation))
        {
            Follow(view.Continues, conversation);
        }

        _conversation = conversation;
        _typedFor = Draft.Length == 0 ? null : _typedFor ?? conversation;
        if (view.Earlier)
        {
            LeftBefore(view);
        }

        _after = Added(view);
        if (!view.More)
        {
            Shed();
        }

        TellStart();
        Status = Lines.Count == 0 && !HasMore ? ChatWords.Nothing : null;
    }

    // The place to read on from. A chat that began without a message still has one, so no hole opens when many messages come at once.
    private long? Added(MateMessagesView view)
    {
        Hear(view.Messages ?? [], _after);
        return _lines.Take(view.Messages ?? [], _after) ?? (_began ? view.Before : null);
    }

    // Older messages are above the first ones, where they can be read; between two reads they are only left out.
    private void LeftBefore(MateMessagesView view)
    {
        if (_after is not null)
        {
            _lines.Divide(ChatWords.LeftOut);
        }
        else if (!_began)
        {
            if (_lines.IsBare)
            {
                Began(view);
            }
            else
            {
                _lines.Divide(Subject.Older);
            }
        }
    }

    // The other side started again. Its old transcript goes on after the last message here (issue 5966), a new one starts over.
    private void Follow(bool sameTranscript, string conversation)
    {
        if (!sameTranscript)
        {
            _earlier &= !_lines.IsBare;
            _lines.Leave();
            _after = null;
            ForgetPlace();
            ForgetNews();
        }
        else if (string.Equals(_typedFor, _conversation, StringComparison.Ordinal))
        {
            _typedFor = conversation;
        }
    }
}
