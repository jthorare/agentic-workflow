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

    /// <summary>Gets or sets what has VoiceOver speak: what a read that a person asked for has brought, and new messages.</summary>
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
    /// <returns>How many messages came, or null when nothing was read to the end.</returns>
    internal async Task<int?> LoadOlder()
    {
        if (_loading || _waits || _running is null || !CanAsk || _conversation is not { } conversation)
        {
            return null;
        }

        (_loading, OlderNote) = (true, null);
        using var done = new CancellationTokenSource();
        var slow = SayLoading(done.Token);
        try
        {
            return await Page(conversation).ConfigureAwait(true);
        }
        finally
        {
            _loading = false;
            await done.CancelAsync().ConfigureAwait(true);
            await slow.ConfigureAwait(true);
        }
    }

    /// <summary>A person asked for older messages by a press, not by scrolling: reads them and says once what came of it, also a failure or a pause.</summary>
    /// <returns>When the answer is in.</returns>
    internal async Task LoadAsked()
    {
        AllowOlder();
        var came = await LoadOlder().ConfigureAwait(true);
        // why: live messages can fill the chat while the button stands; nothing is read then, and a press must not stay silent
        if (came is null && HasMore && _lines.IsFull)
        {
            TellStart();
            came = 0;
        }

        // why: without a number the button is back with its words; a chat that left the screen has neither
        var words = came switch
        {
            > 0 => ChatWords.Loaded(came.Value),
            0 => Start ?? ChatWords.NoOlder,
            _ => HasOlderFailed ? OlderNote : null,
        };
        if (words is not null)
        {
            Announce?.Invoke(words);
        }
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
    private async Task<int?> Page(string conversation)
    {
        for (var empty = 0; empty < MostEmpty; empty++)
        {
            if (_place is not { } place || ReadOlder is not { } read)
            {
                return null;
            }

            var got = await read(place, conversation, CancellationToken.None).ConfigureAwait(true);
            // why: the chat left the screen, or the other side started again meanwhile
            if (Gone(conversation, place))
            {
                OlderNote = null;
                return null;
            }

            if (got.IsError)
            {
                return Fail(got.Error);
            }

            if (Add(got.Value, place) is var came && (came > 0 || !CanAsk))
            {
                OlderNote = null;
                return came;
            }
        }

        _waits = true;
        OlderNote = ChatWords.OlderPaused;
        return null;
    }

    private bool Gone(string conversation, long place) => _running is null || !Is(_conversation, conversation) || _place != place;

    // How many messages of the page now stand above the others.
    private int Add(MateMessagesView page, long place)
    {
        var messages = page.Messages ?? [];
        // why: an older Sindri ignores 'before' and answers the newest ones, which must never stand here twice
        var goesBack = messages.All(m => m.Seq < place) && (!page.Earlier || page.Before < place);
        (_place, _earlier) = (goesBack ? page.Before : null, !goesBack || page.Earlier);
        var came = 0;
        if (goesBack)
        {
            came = _lines.Prepend(messages);
            // why: an older message can be one that was in doubt
            DropStaleReason();
            Keep();
        }

        TellStart();
        return came;
    }

    // Nothing when the read can be tried again; no message, and no more to come, when the place is gone.
    private int? Fail(Error error)
    {
        if (Is(error.Code, Subject.PlaceRefused))
        {
            (_place, OlderNote) = (null, null);
            TellStart();
            return 0;
        }

        (_waits, OlderNote) = (true, ChatWords.OlderFailed);
        return null;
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
