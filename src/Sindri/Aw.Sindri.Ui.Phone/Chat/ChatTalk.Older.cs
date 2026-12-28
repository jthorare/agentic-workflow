using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <content>Reads back to the start of the conversation (issue 6039).</content>
internal sealed partial class ChatTalk
{
    // a page can be empty, because Sindri reads only so much of the transcript at once
    private const int MostEmpty = 10;

    private static readonly TimeSpan _slow = TimeSpan.FromMilliseconds(500);

    // where to ask older messages before; null when that can't be asked
    private long? _place;

    // why: every poll says the same about older messages, and the place must not go back to where reading began
    private bool _began;
    private bool _earlier;
    private bool _loading;
    private bool _waits;

    /// <summary>Raised when an answer without a message says where older ones are: no row comes that would make the view ask.</summary>
    internal event EventHandler? OlderFound;

    /// <summary>Gets what reads the messages before a place; null leaves older messages to the computer.</summary>
    internal Func<long, string, CancellationToken, Task<Result<MateMessagesView>>>? ReadOlder { get; init; }

    /// <summary>Gets or sets what has VoiceOver speak what a read that a person asked for has brought.</summary>
    internal Action<string>? Announce { get; set; }

    /// <summary>Gets the line above the first message when older ones can't be shown, or null.</summary>
    public string? Start { get; private set => Set(ref field, value); }

    /// <summary>Gets what reading older messages says while it takes long or after it failed, or null.</summary>
    public string? OlderNote
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasOlderFailed));
        }
    }

    /// <summary>Gets a value indicating whether the note waits for a press or the next scroll, after a failed read or many empty pages.</summary>
    public bool HasOlderFailed => Is(OlderNote, ChatWords.OlderFailed) || Is(OlderNote, ChatWords.OlderPaused);

    private bool HasMore => _earlier || _lines.LetGo;

    private bool CanAsk => HasMore && ReadOlder is not null && _place is not null && !_lines.IsFull;

    /// <summary>Reads the page before the oldest message, if there is one to read now. One request is on its way at most.</summary>
    /// <returns>When the answer is in.</returns>
    internal async Task LoadOlder()
    {
        if (_loading || _waits || _running is null || !CanAsk || _conversation is not { } conversation)
        {
            return;
        }

        (_loading, OlderNote) = (true, null);
        using var done = new CancellationTokenSource();
        var slow = SayLoading(done.Token);
        try
        {
            await Page(conversation).ConfigureAwait(true);
        }
        finally
        {
            _loading = false;
            await done.CancelAsync().ConfigureAwait(true);
            await slow.ConfigureAwait(true);
        }
    }

    /// <summary>A person asked for older messages by a press, not by scrolling: reads them.</summary>
    /// <returns>When the answer is in.</returns>
    internal Task LoadAsked()
    {
        AllowOlder();
        return LoadOlder();
    }

    /// <summary>A person pressed the note or scrolled again, so a read that failed is tried once more.</summary>
    internal void AllowOlder()
    {
        if (_waits)
        {
            (_waits, OlderNote) = (false, null);
        }
    }

    private async Task SayLoading(CancellationToken done)
    {
        await Task.Delay(_slow, _clock, done).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (!done.IsCancellationRequested)
        {
            OlderNote = ChatWords.LoadingOlder;
        }
    }

    // Goes on over empty pages until one brings messages.
    private async Task Page(string conversation)
    {
        for (var empty = 0; empty < MostEmpty; empty++)
        {
            if (_place is not { } place || ReadOlder is not { } read)
            {
                return;
            }

            var got = await read(place, conversation, CancellationToken.None).ConfigureAwait(true);
            // why: the chat left the screen, or the other side started again meanwhile
            if (_running is null || !Is(_conversation, conversation) || _place != place)
            {
                OlderNote = null;
                return;
            }

            if (got.IsError)
            {
                Fail(got.Error);
                return;
            }

            if (Add(got.Value, place) || !CanAsk)
            {
                OlderNote = null;
                return;
            }
        }

        _waits = true;
        OlderNote = ChatWords.OlderPaused;
    }

    // True when the page brought messages.
    private bool Add(MateMessagesView page, long place)
    {
        var messages = page.Messages ?? [];
        // why: an older Sindri ignores 'before' and answers the newest ones, which must never stand here twice
        var goesBack = messages.All(m => m.Seq < place) && (!page.Earlier || page.Before < place);
        (_place, _earlier) = (goesBack ? page.Before : null, !goesBack || page.Earlier);
        if (goesBack)
        {
            _lines.Prepend(messages);
            // why: an older message can be one that was in doubt
            DropStaleReason();
            Keep();
        }

        TellStart();
        return goesBack && messages.Count > 0;
    }

    private void Fail(Error error)
    {
        if (Is(error.Code, Subject.PlaceRefused))
        {
            (_place, OlderNote) = (null, null);
            TellStart();
            return;
        }

        (_waits, OlderNote) = (true, ChatWords.OlderFailed);
    }

    // The first answer of a conversation that has older messages says where they are asked, also when it holds none.
    private void Began(MateMessagesView view)
    {
        _earlier = true;
        _place = view.Messages is [var first, ..] ? first.Seq : view.Before;
        _began = _place is not null;
        if (_began && view.Messages is not { Count: > 0 })
        {
            OlderFound?.Invoke(this, EventArgs.Empty);
        }
    }

    // why: the lines of the conversation before stand above the new one's, so nothing older can go on top
    private void ForgetPlace() => (_place, _began, _waits, OlderNote) = (null, false, false, null);

    private void TellStart() => Start = HasMore && !CanAsk ? Subject.Older : null;
}
