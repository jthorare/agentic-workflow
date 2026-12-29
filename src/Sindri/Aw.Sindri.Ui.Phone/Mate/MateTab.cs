using System.Collections.Specialized;
using System.ComponentModel;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>
/// The Mate tab: the chat, and the Mate's terminal one tap away. On the closed phone the terminal covers the chat; on the open one it stands beside it.
/// Only what a person sees reads or streams.
/// </summary>
internal sealed class MateTab : ObservableObject, IPhoneTab, IChatHost, IDisposable
{
    // what of the chat decides how the page looks
    private static readonly string[] _retold = [nameof(ChatTalk.HasNoChat), nameof(ChatTalk.Draft), nameof(ChatTalk.Note), nameof(ChatTalk.IsAsking)];

    private bool _on;
    private bool _opened;
    private bool _behind;   // the open terminal waits behind the chat until the phone opens again
    private bool _starting;

    /// <summary>The tab over its two parts.</summary>
    /// <param name="mate">Where the Mate stands, Start and Restart, and its terminal.</param>
    /// <param name="chat">The chat.</param>
    internal MateTab(PhoneMateViewModel mate, ChatTalk chat)
    {
        (Mate, Chat) = (mate, chat);
        Mate.WantsTerminal = false;
        OpenTerminal = new PhoneCommand(() => Open(on: true));
        Back = new PhoneCommand(() => Open(on: false));
        Mate.PropertyChanged += OnMate;
        Chat.PropertyChanged += OnChat;
        Chat.Lines.CollectionChanged += OnLines;
        Follow();
    }

    /// <summary>Gets where the Mate stands, and its terminal.</summary>
    public PhoneMateViewModel Mate { get; }

    /// <summary>Gets the chat.</summary>
    public ChatTalk Chat { get; }

    /// <inheritdoc />
    public PhoneCommand Reload => Mate.Reload;

    bool IPhoneTab.HoldsText => Chat.Draft.Length > 0;

    /// <summary>Gets what opens the terminal.</summary>
    public PhoneCommand OpenTerminal { get; }

    /// <summary>Gets what closes it.</summary>
    public PhoneCommand Back { get; }

    /// <summary>Gets or sets a value indicating whether the chat and the terminal have room side by side; the view sets it.</summary>
    public bool IsWide
    {
        get;
        set
        {
            // why: closing the phone puts the terminal over the chat, and over the box a person types in
            _behind = !value && (_behind || (field && IsTypingInChat));
            Set(ref field, value);
            Follow();
        }
    }

    /// <summary>Gets or sets a value indicating whether the chat's box has the focus; the view sets it.</summary>
    internal bool IsTypingInChat { private get; set; }

    /// <inheritdoc />
    public object? Tools => ShowsTerminal ? Mate.Tools : null;

    /// <summary>Gets a value indicating whether the terminal shows. A Mate that doesn't run has none.</summary>
    public bool ShowsTerminal => _opened && !_behind && Mate.IsRunning;

    /// <summary>Gets the words of the button that puts the terminal away: what one tap on it does in this layout.</summary>
    public string BackLabel => IsWide ? "Hide terminal" : "Chat";

    /// <summary>Gets what a screen reader calls that button: the closed phone's short word says too little by itself.</summary>
    public string BackName => IsWide ? BackLabel : "Back to the chat";

    /// <summary>
    /// Gets a value indicating whether the message box shows. Without a chat it stays for text that was typed, and while somebody is in it.
    /// It makes way while Start or Restart asks "are you sure": the two answers need the room.
    /// </summary>
    public bool ShowsBox => !Mate.IsAsking && (!Chat.HasNoChat || Chat.Draft.Length > 0 || IsTyping);

    /// <summary>
    /// Gets a value indicating whether what waits above the box may lead the chat's page: a question of the Mate, or a note. Never while somebody
    /// types: the box stays where the keyboard leaves it.
    /// </summary>
    public bool ChatMayScroll => !IsTyping && ChatLeads is not null;

    /// <summary>Gets what waits above the box: that the Mate asks, or the note; null when neither.</summary>
    public string? ChatLeads => Chat.IsAsking ? "asks" : Chat.Note;

    /// <inheritdoc />
    public bool AskingIsMain => !Mate.IsAsking;

    /// <summary>Gets a value indicating whether the chat shows.</summary>
    public bool ShowsChat => IsWide || !ShowsTerminal;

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

    /// <summary>
    /// Gets a value indicating whether there is nothing to read or lose here: the Mate is stopped, can't be told or has no chat, no text waits,
    /// and nobody is typing.
    /// </summary>
    public bool IsEmpty => (Mate.IsKnownStopped || Mate.IsUnsure || Chat.HasNoChat) && !ShowsTerminal && Chat.Lines.Count == 0 && Chat.Draft.Length == 0 && Chat.Note is null && !IsTyping;

    /// <summary>Gets a value indicating whether the button that starts the Mate, or reads it again, is the one to tap.</summary>
    public bool ActionIsMain => Mate.IsKnownStopped || Mate.IsUnsure || Mate.IsSlow || Mate.IsStillOpen;

    /// <summary>Gets the title of the empty page.</summary>
    public string Title
    {
        get
        {
            if (Mate.IsStarting)
            {
                return MateWords.Starting;
            }

            if (Mate.IsUnsure)
            {
                return MateWords.UnsureTitle;
            }

            if (Mate.IsStillOpen && !Mate.IsRunning)
            {
                return MateWords.WaitingTitle;
            }

            return Mate.IsKnownStopped ? MateWords.StoppedTitle : MateWords.NoChatTitle;
        }
    }

    /// <summary>Gets the line about the Mate. On the empty page it is the sentence under the title, and a question or a start takes its place.</summary>
    public string Line
    {
        get
        {
            if (Mate.IsChecking)
            {
                return MateWords.Checking;
            }

            if (!IsEmpty)
            {
                return Mate.Message;
            }

            if (Mate.IsAsking || (Mate.IsStarting && !Mate.IsSlow))
            {
                return string.Empty;
            }

            if (Mate.Message.Length > 0 && !string.Equals(Mate.Message, MateWords.Stopped, StringComparison.Ordinal))
            {
                return Mate.Message;
            }

            return Mate.IsKnownStopped ? MateWords.StartToChat : MateChatWords.NoChat;
        }
    }

    /// <summary>Gets a value indicating whether the terminal's button is the one to tap: there is no chat, and no question is up.</summary>
    public bool TerminalIsMain => Chat.HasNoChat && !Mate.IsAsking;

    /// <summary>Gets a value indicating whether the button that opens the terminal shows.</summary>
    public bool OffersTerminal => Mate.IsRunning && !Mate.IsStarting && (!_opened || _behind);

    /// <summary>The tab of one computer.</summary>
    /// <param name="context">What it is made from.</param>
    /// <returns>The view model.</returns>
    internal static MateTab For(PhoneTabContext context)
    {
        var mate = PhoneMateViewModel.For(context);
        try
        {
            var tab = new MateTab(mate, new ChatTalk(
                (after, conversation, cancellationToken) => context.Api.GetMateMessages(context.Address(), after, conversation, cancellationToken),
                (body, cancellationToken) => context.Api.MessageMate(context.Address(), body, cancellationToken),
                context.Clock,
                MateChatWords.Subject)
            {
                ReadOlder = (before, conversation, cancellationToken) => context.Api.GetOlderMateMessages(context.Address(), before, conversation, cancellationToken),
                Announce = context.Announce,
            });
            mate = null; // why: the tab disposes it from here on
            return tab;
        }
        finally
        {
            mate?.Dispose();
        }
    }

    /// <inheritdoc />
    public void Keep(bool picture) => Chat.KeepsNews = picture;

    /// <inheritdoc />
    public void LookedAway() => Chat.ForgetNews();

    /// <inheritdoc />
    public void Shown(bool on)
    {
        _on = on;
        Mate.Shown(on);
        Follow();
        if (!on)
        {
            Chat.Quiet();
        }
    }

    public void Dispose()
    {
        Shown(on: false);
        Mate.PropertyChanged -= OnMate;
        Chat.PropertyChanged -= OnChat;
        Chat.Lines.CollectionChanged -= OnLines;
        Mate.Dispose();
    }

    private void Open(bool on)
    {
        (_opened, _behind) = (on, false);
        Follow();
    }

    private void OnMate(object? sender, PropertyChangedEventArgs e)
    {
        // why: the Mate after a restart gets its own time to bring a chat
        if (_starting && !Mate.IsStarting)
        {
            Chat.WaitAgain();
        }

        _starting = Mate.IsStarting;
        if (string.Equals(e.PropertyName, nameof(PhoneMateViewModel.IsRunning), StringComparison.Ordinal) || string.Equals(e.PropertyName, nameof(PhoneMateViewModel.IsKnownStopped), StringComparison.Ordinal))
        {
            Follow();   // why: it tells too
        }
        else
        {
            Retell();
        }
    }

    private void OnLines(object? sender, NotifyCollectionChangedEventArgs e) => Retell();

    // why: a chat that went away may mean that the Mate stopped
    private void OnChat(object? sender, PropertyChangedEventArgs e)
    {
        if (_on && !Chat.HasChat && string.Equals(e.PropertyName, nameof(ChatTalk.HasChat), StringComparison.Ordinal))
        {
            Mate.Reload.Execute(parameter: null);
        }

        if (e.PropertyName is { } name && _retold.Contains(name))
        {
            Retell();
        }
    }

    private void Follow()
    {
        Mate.WantsTerminal = _opened && !_behind;
        Chat.IsOff = !Mate.IsRunning;
        // why: the terminal covers the chat, also while no link is there to read
        if (!ShowsChat)
        {
            Chat.ForgetNews();
        }

        Chat.Shown(_on && Mate.IsRunning && ShowsChat);
        Retell();
    }

    private void Retell()
    {
        foreach (var name in (string[])[nameof(ShowsTerminal), nameof(Tools), nameof(ShowsChat), nameof(BackLabel), nameof(BackName), nameof(ShowsBox), nameof(IChatHost.ShowsFoot), nameof(OffersTerminal), nameof(IsEmpty), nameof(Title), nameof(Line), nameof(TerminalIsMain), nameof(ActionIsMain), nameof(ChatMayScroll), nameof(ChatLeads), nameof(AskingIsMain)])
        {
            OnChanged(name);
        }
    }
}
