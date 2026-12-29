using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.SessionPage;

/// <summary>
/// The page of one agent's session: its chat and its terminal. On the closed phone one covers the other; on the open one they stand side by side. A session without
/// a chat, or before its chat is there, is its terminal. Only what a person sees reads or streams.
/// </summary>
internal sealed partial class SessionTab : ObservableObject, IPhoneTab, IChatHost, IDisposable
{
    private readonly Func<IWallTerminal> _open;
    private readonly TimeProvider _clock;
    private readonly bool _keepsTalk;

    private IWallTerminal? _terminal;
    private bool _on;
    private bool _wasOn;
    private bool _wantsTerminal;
    private bool _answered;
    private DateTimeOffset? _readAt;
    private string? _closed;

    private object? TerminalTools { get; set; }

    private bool SourceTakes { get; set; } = true;

    private bool Ended { get; set; }

    /// <summary>The page over its ports.</summary>
    /// <param name="target">The session.</param>
    /// <param name="source">Its conversation.</param>
    /// <param name="open">Opens its terminal.</param>
    /// <param name="memory">Keeps what was not sent, also after the app ends.</param>
    /// <param name="clock">The clock.</param>
    internal SessionTab(WallTarget target, ISessionSource source, Func<IWallTerminal> open, IChatMemory memory, TimeProvider clock)
    {
        (_open, _clock) = (open, clock);
        _keepsTalk = target.KeepsTalk;
        Chat = new ChatTalk((after, conversation, cancellationToken) => Read(source, after, conversation, cancellationToken), source.Send, clock, SessionWords.Subject)
        {
            ReadOlder = source.ReadOlder,
        };
        Chat.Remember(memory);
        OpenTerminal = new PhoneCommand(() => Want(terminal: true));
        Back = new PhoneCommand(() => Want(terminal: false));
        Reload = new PhoneCommand(ReadAgain);
        Chat.PropertyChanged += OnChat;
        Chat.Changed += OnTalk;
        Chat.Lines.CollectionChanged += OnLines;
    }

    /// <summary>Sets a value indicating whether the person types in the terminal; then a chat that arrives waits behind its button.</summary>
    internal bool IsTypingThere
    {
        private get;
        set
        {
            field = value;
            if (value && !HasTalk)
            {
                Want(terminal: true);
            }
        }
    }

    /// <summary>Sets what says that the session's own id is still looked for.</summary>
    internal Func<bool> Seeks
    {
        private get;
        init;
    } = static () => false;

    /// <summary>Gets the chat.</summary>
    public ChatTalk Chat { get; }

    /// <inheritdoc />
    public PhoneCommand Reload { get; }

    /// <inheritdoc />
    public PhoneCommand OpenTerminal { get; }

    /// <summary>Gets what goes back to the chat.</summary>
    public PhoneCommand Back { get; }

    /// <summary>Gets the terminal's screen, or null while there is none.</summary>
    public Control? Screen { get; private set => Set(ref field, value); }

    /// <inheritdoc />
    public object? Tools => ShowsTerminal ? TerminalTools : null;

    /// <summary>Gets or sets a value indicating whether chat and terminal have room side by side; the view sets it.</summary>
    public bool IsWide
    {
        get;
        set
        {
            // why: closing the phone leaves one of the two, and it must be the one a person types in
            if (field && !value)
            {
                _wantsTerminal = !Ended && (IsTypingThere || (_wantsTerminal && !IsTyping));
            }

            field = value;
            Follow();
        }
    }

    /// <summary>Gets or sets a value indicating whether the message box has the focus; the view sets it.</summary>
    public bool IsTyping
    {
        get;
        set
        {
            field = value;
            Retell();
        }
    }

    /// <summary>Gets a value indicating whether the chat shows.</summary>
    public bool ShowsChat => HasTalk && (IsWide || !_wantsTerminal);

    /// <summary>Gets a value indicating whether the terminal shows.</summary>
    // why: side by side an ended session's terminal has no button that takes it away, so it goes, also one a fold left wanted
    public bool ShowsTerminal => !_keepsTalk || (HasTalk && IsWide ? !Ended : _wantsTerminal || (!HasTalk && _answered));

    /// <summary>Gets a value indicating whether the button that opens the terminal shows.</summary>
    public bool OffersTerminal => !IsWide && !ShowsTerminal && !Ended;

    /// <summary>Gets a value indicating whether the button that goes back to the chat shows.</summary>
    public bool OffersChat => !IsWide && _wantsTerminal && HasTalk;

    /// <summary>Gets a value indicating whether the row of those two buttons shows. It makes way while somebody types.</summary>
    public bool ShowsSwitch => (OffersTerminal || OffersChat) && !IsTyping;

    /// <summary>Gets the line about a chat that isn't there, or null.</summary>
    public string? Line
    {
        get
        {
            if (!_keepsTalk || HasTalk)
            {
                return null;
            }

            if (_wasOn && !_on)
            {
                return SessionWords.Away;
            }

            // why: an agent may have run for long, so nothing says that it has to start until the computer answered
            return _answered ? _closed ?? Chat.Status : SessionWords.Loading;
        }
    }

    /// <inheritdoc />
    public bool AskingIsMain => true;

    /// <inheritdoc />
    public bool ShowsBox => Takes || Chat.Draft.Length > 0;

    /// <inheritdoc />
    public bool ShowsFoot => ShowsBox || BoxLine is not null;

    /// <inheritdoc />
    public bool ChatMayScroll => !IsTyping && ChatLeads is not null;

    /// <inheritdoc />
    public string? ChatLeads => Chat.IsAsking ? "asks" : Chat.Note;

    private bool Takes => SourceTakes && !Ended;

    private bool HasTalk => _keepsTalk && _closed is null && (Chat.HasChat || Chat.Lines.Count > 0 || Chat.Draft.Length > 0);

    /// <summary>The session has another id now.</summary>
    /// <param name="target">The session.</param>
    internal void Retarget(WallTarget target) => _terminal?.Retarget(target);

    /// <inheritdoc />
    public void Shown(bool on)
    {
        _on = on;
        _wasOn |= on;
        Chat.IsOff = _wasOn && !on;
        Follow();
    }

    /// <inheritdoc />
    public void LinkGaveUp()
    {
        // why: a page that never came on would go on saying that its chat loads
        _wasOn = true;
        Retell();
    }

    public void Dispose()
    {
        Shown(on: false);
        Chat.PropertyChanged -= OnChat;
        Chat.Changed -= OnTalk;
        Chat.Lines.CollectionChanged -= OnLines;
        // why: a send still open answers this chat later, and its page no longer owns what is kept
        Chat.LetGo();
    }

    private async Task<Result<MateMessagesView>> Read(ISessionSource source, long? after, string? conversation, CancellationToken cancellationToken)
    {
        var read = await source.Read(after, conversation, cancellationToken).ConfigureAwait(true);
        _answered = true;
        if (read.IsError)
        {
            return read.Error;
        }

        (SourceTakes, Ended, _readAt) = (read.Value.CanSend, string.Equals(read.Value.Chat.State, "ended", StringComparison.Ordinal), _clock.GetUtcNow());
        _closed = read.Value.Closed;
        return read.Value.Chat;
    }

    private void Want(bool terminal)
    {
        _wantsTerminal = terminal;
        Follow();
    }

    private void ReadAgain()
    {
        Chat.Shown(on: false);
        Follow();
    }

    private void OnChat(object? sender, PropertyChangedEventArgs e) => Follow();

    private void OnTalk(object? sender, EventArgs e) => Follow();

    private void OnLines(object? sender, NotifyCollectionChangedEventArgs e) => Follow();

    private void Follow()
    {
        Chat.CanType = Takes;
        // why: a chat that isn't there yet is still asked for, behind the terminal
        // why: the own id is found by the chat's reads, also while the terminal covers a chat with typed text
        Chat.Shown(_on && _keepsTalk && (ShowsChat || !HasTalk || Seeks()));
        Stream();
        Retell();
    }

    private void Stream()
    {
        if (_on && ShowsTerminal)
        {
            if (_terminal is null)
            {
                _terminal = _open();
                (TerminalTools, Screen) = (_terminal.TakeTools(), _terminal.View);
            }

            return;
        }

        _terminal?.Dispose();
        _terminal = null;
        // why: a page that is only away keeps its last picture
        if (!ShowsTerminal)
        {
            (TerminalTools, Screen) = (null, null);
        }
    }

    private void Retell()
    {
        foreach (var name in (string[])[nameof(ShowsChat), nameof(ShowsTerminal), nameof(Tools), nameof(OffersTerminal), nameof(OffersChat), nameof(ShowsSwitch), nameof(Line),
            nameof(ShowsBox), nameof(ShowsFoot), nameof(BoxLine), nameof(ChatMayScroll), nameof(ChatLeads)])
        {
            OnChanged(name);
        }
    }
}
