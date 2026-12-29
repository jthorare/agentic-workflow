using System.Collections.ObjectModel;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>
/// A chat with an agent (issue 5668): what its transcript says, and what you send into it. A text keeps one id, so a send whose answer got lost can be tapped again
/// and it never arrives twice; nothing is sent again by itself. It reads every second while something is on its way, else every five, and only while it is seen.
/// </summary>
#pragma warning disable CA1001 // why: Shown(false) disposes the source, and the tab says it whenever the chat, the app or the link goes
internal sealed partial class ChatTalk : ObservableObject
#pragma warning restore CA1001
{
    // why: the server may see a new agent's session only some seconds after its start
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan _soon = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _calm = TimeSpan.FromSeconds(5);

    private readonly Func<long?, string?, CancellationToken, Task<Result<MateMessagesView>>> _read;
    private readonly Func<MateMessageBody, CancellationToken, Task<Result<MateMessageResult>>> _send;
    private readonly TimeProvider _clock;

    private readonly ChatLines _lines;
    private CancellationTokenSource? _running;
    private string? _conversation;
    private string? _typedFor;
    private long? _after;
    private IChatMemory? _memory;
    private DateTimeOffset? _missingSince;
    private bool _sending;

    /// <summary>The chat over its ports.</summary>
    /// <param name="read">Reads what came after a place in a conversation.</param>
    /// <param name="send">Sends one message.</param>
    /// <param name="clock">Times the reads and dates the ids.</param>
    /// <param name="subject">What is special about the other side.</param>
    internal ChatTalk(Func<long?, string?, CancellationToken, Task<Result<MateMessagesView>>> read, Func<MateMessageBody, CancellationToken, Task<Result<MateMessageResult>>> send, TimeProvider clock, ChatSubject subject)
    {
        (_read, _send, _clock, _lines, Subject, Status) = (read, send, clock, new ChatLines(clock, subject), subject, subject.Waiting);
        Send = new PhoneCommand(Deliver);
    }

    /// <summary>Gets what is special about the other side.</summary>
    public ChatSubject Subject { get; }

    /// <summary>Gets the messages (<see cref="ChatBubble"/>) and dividers (<see cref="ChatDivider"/>), oldest first.</summary>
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
            Keep(soon: true);
        }
    } = string.Empty;

    /// <summary>Gets a value indicating whether Send does something.</summary>
    public bool CanSend => CanRetry && !string.IsNullOrWhiteSpace(Draft);

    /// <summary>Gets a value indicating whether a message can be sent now.</summary>
    public bool CanRetry => CanType && HasChat && !IsOff && !IsAsking && !_sending;

    /// <summary>Gets why the last text wasn't sent, or null.</summary>
    public string? Note
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(NeedsTerminal));
            OnChanged(nameof(IsRefused));
        }
    }

    /// <summary>Gets a value indicating whether the note says that Sindri refused the text.</summary>
    public bool IsRefused => Note?.StartsWith(ChatWords.NotSent, StringComparison.Ordinal) == true;

    /// <summary>Gets a value indicating whether the last text is one that only the terminal takes.</summary>
    public bool NeedsTerminal => Subject.HasTerminal && (Is(Note, Subject.NoCommands) || Is(Note, Subject.NoHelp));

    /// <summary>Gets why no message shows or the read failed, or null.</summary>
    public string? Status { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the other side turned out to have no chat. A failed read says nothing about that.</summary>
    public bool HasNoChat { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the other side has a chat.</summary>
    public bool HasChat { get; private set => Tell(ref field, value); }

    /// <summary>Gets a value indicating whether the other side is working.</summary>
    public bool IsWorking { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the other side waits for an answer that only its terminal takes.</summary>
    public bool IsAsking { get; private set => Tell(ref field, value); }

    /// <summary>Gets or sets a value indicating whether the other side doesn't run: the messages stay, and nothing can be sent.</summary>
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
            (IsWorking, IsAsking) = (false, false);
            WaitAgain();
        }
    }

    /// <summary>Gets or sets a value indicating whether messages came while a person read further up; the view sets it.</summary>
    public bool HasNew { get; set => Set(ref field, value); }

    /// <summary>Gets what sends the text once.</summary>
    public PhoneCommand Send { get; }

    /// <summary>Gives a chat that is missing its full time again.</summary>
    internal void WaitAgain()
    {
        (_missingSince, HasNoChat) = (null, false);
        // why: the page says that the other side doesn't run, so "waiting" would contradict it
        Status = Lines.Count > 0 || IsOff ? null : Subject.Waiting;
    }

    /// <summary>Drops what only a live read can say: that the other side works, or asks. The next read says it again.</summary>
    internal void Quiet() => (IsWorking, IsAsking) = (false, false);

    /// <summary>Whether the chat is on the screen with the link up and the other side running. Only then it reads.</summary>
    /// <param name="on">True while it is.</param>
    internal void Shown(bool on)
    {
        if (on && _running is null)
        {
            BeginReads();
        }
        else if (!on && _running is not null)
        {
            if (!KeepsNews)
            {
                ForgetNews();
            }

            EndReads();
        }
    }

    private void BeginReads()
    {
        _running = new CancellationTokenSource();
        _ = Watch(_running.Token);
    }

    private void EndReads()
    {
        if (_running is { } stopped)
        {
            // why: only here, where reading stops: a page whose link is down says "not on the screen" after every key
            _memory?.Flush();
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

                // why: time alone lets a delivered message be taken away, also while the reads fail
                foreach (var bubble in _lines.Open)
                {
                    bubble.Offer();
                }

                await Task.Delay(IsWorking || _lines.Expects ? _soon : _calm, _clock, stop).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The chat left the screen.
        }
    }

    private static bool Is(string? word, string expected) => string.Equals(word, expected, StringComparison.Ordinal);

    private void Tell(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        Set(ref field, value, name);
        OnChanged(nameof(CanSend));
        OnChanged(nameof(CanRetry));
    }
}
