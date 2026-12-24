using System.ComponentModel;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>
/// The Mate tab: the chat, and the Mate's terminal one tap away. On the closed phone the terminal covers the chat; on the open one it stands beside it.
/// Only what a person sees reads or streams.
/// </summary>
internal sealed class MateTab : ObservableObject, IPhoneTab, IDisposable
{
    private bool _on;
    private bool _opened;

    /// <summary>The tab over its two parts.</summary>
    /// <param name="mate">Where the Mate stands, Start and Restart, and its terminal.</param>
    /// <param name="chat">The chat.</param>
    internal MateTab(PhoneMateViewModel mate, MateChat chat)
    {
        (Mate, Chat) = (mate, chat);
        Mate.WantsTerminal = false;
        OpenTerminal = new PhoneCommand(() => Open(on: true));
        Back = new PhoneCommand(() => Open(on: false));
        Mate.PropertyChanged += OnMate;
        Chat.PropertyChanged += OnChat;
        Follow();
    }

    /// <summary>Gets where the Mate stands, and its terminal.</summary>
    public PhoneMateViewModel Mate { get; }

    /// <summary>Gets the chat.</summary>
    public MateChat Chat { get; }

    /// <inheritdoc />
    public PhoneCommand Reload => Mate.Reload;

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
            Set(ref field, value);
            Follow();
        }
    }

    /// <summary>Gets a value indicating whether the terminal shows. A Mate that doesn't run has none.</summary>
    public bool ShowsTerminal => _opened && Mate.IsRunning;

    /// <summary>Gets a value indicating whether the chat shows.</summary>
    public bool ShowsChat => IsWide || !ShowsTerminal;

    /// <summary>Gets a value indicating whether the Mate is stopped and nothing was said, so the page is only about starting it.</summary>
    public bool IsEmpty => Mate.IsKnownStopped && Chat.Lines.Count == 0;

    /// <summary>Gets the line about the Mate.</summary>
    public string Line => IsEmpty && string.Equals(Mate.Message, MateWords.Stopped, StringComparison.Ordinal) ? MateWords.StartToChat : Mate.Message;

    /// <summary>Gets a value indicating whether the terminal's button is the one to tap: there is no chat, and no question is up.</summary>
    public bool TerminalIsMain => Chat.HasNoChat && !Mate.IsAsking;

    /// <summary>Gets a value indicating whether the button that opens the terminal shows.</summary>
    public bool OffersTerminal => Mate.IsRunning && !_opened;

    /// <summary>The tab of one computer.</summary>
    /// <param name="context">What it is made from.</param>
    /// <returns>The view model.</returns>
    internal static MateTab For(PhoneTabContext context)
    {
        var mate = PhoneMateViewModel.For(context);
        try
        {
            var tab = new MateTab(mate, new MateChat(
                (after, conversation, cancellationToken) => context.Api.GetMateMessages(context.Address(), after, conversation, cancellationToken),
                (body, cancellationToken) => context.Api.MessageMate(context.Address(), body, cancellationToken),
                context.Clock));
            mate = null; // why: the tab disposes it from here on
            return tab;
        }
        finally
        {
            mate?.Dispose();
        }
    }

    /// <inheritdoc />
    public void Shown(bool on)
    {
        _on = on;
        Mate.Shown(on);
        Follow();
    }

    public void Dispose()
    {
        Shown(on: false);
        Mate.PropertyChanged -= OnMate;
        Chat.PropertyChanged -= OnChat;
        Mate.Dispose();
    }

    private void Open(bool on)
    {
        _opened = on;
        Follow();
    }

    private void OnMate(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(PhoneMateViewModel.IsRunning), StringComparison.Ordinal) || string.Equals(e.PropertyName, nameof(PhoneMateViewModel.IsKnownStopped), StringComparison.Ordinal))
        {
            Follow();
        }

        Retell();
    }

    // why: a chat that went away may mean that the Mate stopped
    private void OnChat(object? sender, PropertyChangedEventArgs e)
    {
        if (_on && !Chat.HasChat && string.Equals(e.PropertyName, nameof(MateChat.HasChat), StringComparison.Ordinal))
        {
            Mate.Reload.Execute(parameter: null);
        }

        if (string.Equals(e.PropertyName, nameof(MateChat.HasNoChat), StringComparison.Ordinal))
        {
            Retell();
        }
    }

    private void Follow()
    {
        Mate.WantsTerminal = _opened;
        Chat.IsOff = !Mate.IsRunning;
        Chat.Shown(_on && Mate.IsRunning && ShowsChat);
        Retell();
    }

    private void Retell()
    {
        foreach (var name in (string[])[nameof(ShowsTerminal), nameof(ShowsChat), nameof(OffersTerminal), nameof(IsEmpty), nameof(Line), nameof(TerminalIsMain)])
        {
            OnChanged(name);
        }
    }
}
