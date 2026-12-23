using System.Collections.ObjectModel;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>
/// The chat with the Mate (issue 5668): what its transcript says, and what you send into it. A text keeps one id, so a send whose answer got lost can be tapped again
/// and the Mate never gets it twice; nothing is sent again by itself. It reads every second while something is on its way, else every five, and only while it is seen.
/// </summary>
#pragma warning disable CA1001 // why: Shown(false) disposes the source, and the tab says it whenever the chat, the app or the link goes
internal sealed class MateChat : ObservableObject
#pragma warning restore CA1001
{
    // why: the server may see a new Mate's session only some seconds after its start
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan _soon = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _calm = TimeSpan.FromSeconds(5);

    private readonly Func<long?, string?, CancellationToken, Task<Result<MateMessagesView>>> _read;
    private readonly Func<MateMessageBody, CancellationToken, Task<Result<MateMessageResult>>> _send;
    private readonly TimeProvider _clock;

    private readonly MateLines _lines;
    private CancellationTokenSource? _running;
    private string? _conversation;
    private string? _typedFor;
    private long? _after;
    private DateTimeOffset? _missingSince;
    private bool _sending;

    /// <summary>The chat over its ports.</summary>
    /// <param name="read">Reads what came after a place in a conversation.</param>
    /// <param name="send">Sends one message.</param>
    /// <param name="clock">Times the reads and dates the ids.</param>
    internal MateChat(Func<long?, string?, CancellationToken, Task<Result<MateMessagesView>>> read, Func<MateMessageBody, CancellationToken, Task<Result<MateMessageResult>>> send, TimeProvider clock)
    {
        (_read, _send, _clock, _lines) = (read, send, clock, new MateLines(clock));
        Send = new PhoneCommand(Deliver);
    }

    /// <summary>Gets the messages (<see cref="MateBubble"/>) and dividers (<see cref="MateDivider"/>), oldest first.</summary>
    public ObservableCollection<object> Lines => _lines.All;

    /// <summary>Gets or sets the text being typed.</summary>
    public string Draft
    {
        get;
        set
        {
            // why: the reason was about the text before; the box also writes back what it was given
            Note = Is(value, field) ? Note : null;
            Set(ref field, value ?? string.Empty);
            _typedFor = Draft.Length == 0 ? null : _typedFor ?? _conversation;
            OnChanged(nameof(CanSend));
        }
    } = string.Empty;

    /// <summary>Gets a value indicating whether Send does something.</summary>
    public bool CanSend => CanRetry && !string.IsNullOrWhiteSpace(Draft);

    /// <summary>Gets a value indicating whether a message can be sent now.</summary>
    public bool CanRetry => HasChat && !IsOff && !IsAsking && !_sending;

    /// <summary>Gets why the last text wasn't sent, or null.</summary>
    public string? Note
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(NeedsTerminal));
        }
    }

    /// <summary>Gets a value indicating whether the last text is one that only the terminal takes.</summary>
    public bool NeedsTerminal => Is(Note, MateChatWords.OnlyThere);

    /// <summary>Gets why no message shows or the read failed, or null.</summary>
    public string? Status { get; private set => Set(ref field, value); } = MateChatWords.Waiting;

    /// <summary>Gets a value indicating whether the Mate has a chat.</summary>
    public bool HasChat { get; private set => Tell(ref field, value); }

    /// <summary>Gets a value indicating whether the Mate is working.</summary>
    public bool IsWorking { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the Mate waits for an answer that only its terminal takes.</summary>
    public bool IsAsking { get; private set => Tell(ref field, value); }

    /// <summary>Gets or sets a value indicating whether the Mate doesn't run: the messages stay, and nothing can be sent.</summary>
    public bool IsOff
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            Tell(ref field, value);
            _missingSince = null;
            (IsWorking, IsAsking) = (false, false);
            // why: the tab says that the Mate doesn't run, so "waiting" would contradict it
            Status = Lines.Count > 0 || value ? null : MateChatWords.Waiting;
        }
    }

    /// <summary>Gets or sets a value indicating whether messages came while a person read further up; the view sets it.</summary>
    public bool HasNew { get; set => Set(ref field, value); }

    /// <summary>Gets what sends the text once.</summary>
    public PhoneCommand Send { get; }

    /// <summary>Whether the chat is on the screen with the link up and the Mate running. Only then it reads.</summary>
    /// <param name="on">True while it is.</param>
    internal void Shown(bool on)
    {
        if (on && _running is null)
        {
            _running = new CancellationTokenSource();
            _ = Watch(_running.Token);
        }
        else if (!on && _running is { } stopped)
        {
            _running = null;
            stopped.Cancel();
            stopped.Dispose();
        }
    }

    private async Task Watch(CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                while (await ReadOnce(stop).ConfigureAwait(true))
                {
                    // more messages wait
                }

                await Task.Delay(IsWorking || _lines.Expects ? _soon : _calm, _clock, stop).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The chat left the screen.
        }
    }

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
        if (view.Conversation is not { } conversation)
        {
            _missingSince ??= _clock.GetUtcNow();
            Status = _clock.GetUtcNow() - _missingSince < _patience ? MateChatWords.Waiting : MateChatWords.NoChat;
            return;
        }

        _missingSince = null;
        if (_conversation is not null && !Is(_conversation, conversation))
        {
            _lines.Leave();
            _after = null;
        }

        _conversation = conversation;
        _typedFor = Draft.Length == 0 ? null : _typedFor ?? conversation;
        if (view.Earlier)
        {
            _lines.Divide(_after is null ? MateChatWords.Older : MateChatWords.LeftOut);
        }

        _after = _lines.Take(view.Messages ?? [], _after);
        Status = Lines.Count == 0 ? MateChatWords.Nothing : null;
    }

    private async Task Deliver()
    {
        if (!CanSend || _conversation is not { } conversation)
        {
            return;
        }

        if (MateChatWords.IsCommand(Draft))
        {
            Note = MateChatWords.OnlyThere;
            return;
        }

        if (!Is(_typedFor, conversation))
        {
            // why: the text was typed for the conversation before, so one tap only takes the new one
            (_typedFor, Note) = (conversation, MateChatWords.TapAgain);
            return;
        }

        var bubble = MateBubble.Mine(NewId(), MateChatWords.OneLine(Draft).Trim(), _clock, Again);
        _lines.Hold(bubble);
        Draft = string.Empty;
        await Post(bubble, conversation).ConfigureAwait(true);
    }

    private Task Again(MateBubble bubble) =>
        bubble.CanRetry && CanRetry && _conversation is { } conversation && _lines.IsOpen(bubble) ? Post(bubble, conversation) : Task.CompletedTask;

    // why: the id starts with its time, and Sindri refuses one that is older than all it remembers
    private string NewId() => Guid.CreateVersion7(_clock.GetUtcNow()).ToString("D");

    private async Task Post(MateBubble bubble, string conversation)
    {
        bubble.Id ??= NewId();
        bubble.Say(MateChatWords.Sending);
        Note = null;
        Tell(ref _sending, value: true, nameof(CanSend));
        try
        {
            var sent = await _send(new MateMessageBody(bubble.Id, bubble.Text, conversation), CancellationToken.None).ConfigureAwait(true);
            // why: a read may have found it in the transcript while the answer was on the way
            if (_lines.IsOpen(bubble))
            {
                Settle(bubble, sent);
            }
        }
        finally
        {
            Tell(ref _sending, value: false, nameof(CanSend));
        }

        if (_running is not null)
        {
            Shown(on: false);
            Shown(on: true); // reads now, not in five seconds
        }
    }

    private void Settle(MateBubble bubble, Result<MateMessageResult> sent)
    {
        if (!sent.IsError)
        {
            bubble.Say(sent.Value.Outcome is "delivered" or "sent" ? MateChatWords.Sent : MateChatWords.LookThere);
        }
        else if (CardTalk.IsLost(sent.Error))
        {
            bubble.Say(MateChatWords.Lost, canRetry: true);
        }
        else
        {
            Refuse(bubble, "Not sent: " + UntrustedText.Line(sent.Error.Message));
        }
    }

    // Sindri typed nothing. The text goes back into the box, unless another one stands there by now.
    private void Refuse(MateBubble bubble, string why)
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

    private static bool Is(string? word, string expected) => string.Equals(word, expected, StringComparison.Ordinal);

    private void Tell(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        Set(ref field, value, name);
        OnChanged(nameof(CanSend));
        OnChanged(nameof(CanRetry));
    }
}
