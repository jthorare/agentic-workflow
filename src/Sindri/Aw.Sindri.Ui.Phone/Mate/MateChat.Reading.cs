using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <content>Takes what a read of the transcript answered.</content>
internal sealed partial class MateChat
{
    // True when newer messages follow the ones it took.
    private async Task<bool> ReadOnce(CancellationToken stop)
    {
        var read = await _read(_after, _conversation, stop).ConfigureAwait(true);
        stop.ThrowIfCancellationRequested();
        if (read.IsError)
        {
            Status = "Couldn't read the chat: " + UntrustedText.Line(read.Error.Message);
            return false;
        }

        var before = _after;
        Take(read.Value);
        return read.Value.More && _after != before;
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
        Status = HasNoChat ? MateChatWords.NoChat : MateChatWords.Waiting;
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

        _after = _lines.Take(view.Messages ?? [], _after);
        TellStart();
        Status = Lines.Count == 0 && !HasMore ? MateChatWords.Nothing : null;
    }

    // Older messages are above the first ones, where they can be read; between two reads they are only left out.
    private void LeftBefore(MateMessagesView view)
    {
        if (_after is not null)
        {
            _lines.Divide(MateChatWords.LeftOut);
        }
        else if (!_began)
        {
            if (_lines.IsBare)
            {
                Began(view);
            }
            else
            {
                _lines.Divide(MateChatWords.Older);
            }
        }
    }

    // The Mate started again. Its old transcript goes on after the last message here (issue 5966), a new one starts over.
    private void Follow(bool sameTranscript, string conversation)
    {
        if (!sameTranscript)
        {
            _earlier &= !_lines.IsBare;
            _lines.Leave();
            _after = null;
            ForgetPlace();
        }
        else if (string.Equals(_typedFor, _conversation, StringComparison.Ordinal))
        {
            _typedFor = conversation;
        }
    }
}
