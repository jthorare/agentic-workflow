using System.Security.Cryptography;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>
/// What a tap or a reply on a notification does. It works before the app has a screen, because iOS starts the app in the background for a reply. Call it on
/// the UI thread.
/// </summary>
internal sealed class NoticeHost : IDisposable
{
    /// <summary>How long a reply may take. iOS stops the app after about 30 seconds.</summary>
    internal static readonly TimeSpan ReplyWithin = TimeSpan.FromSeconds(22);

    private readonly PhonePorts _ports;
    private readonly PhoneIntentRunner _runner;
    private readonly PhoneIntentDispatcher _dispatcher;
    private volatile PhoneViewModel? _phone;
    private PendingNavigation? _pending;

    /// <summary>Over the head's ports.</summary>
    /// <param name="ports">The ports.</param>
    /// <param name="book">The saved computers when something else already opened them, or null.</param>
    internal NoticeHost(PhonePorts ports, PhoneBook? book = null)
    {
        _ports = ports;
        Book = book ?? new PhoneBook(ports.Store);
        _runner = new PhoneIntentRunner(ports, Book, () => _phone?.Session, options: new IntentRunnerOptions { TotalDeadline = TimeSpan.FromSeconds(20) });
        _dispatcher = new PhoneIntentDispatcher(_runner, Book, new BoardCache(), new IntentSpokenFormatter(), ports.Clock);
        ports.Notices.Offer(NoticeCategories.For(Book.Data));
    }

    /// <summary>Gets the saved computers, which the screens share.</summary>
    internal PhoneBook Book { get; }

    /// <summary>The app has its screen: a tap that came before it is followed.</summary>
    internal void Attach(PhoneViewModel phone)
    {
        _phone = phone;
        if (_pending is { } target)
        {
            _pending = null;
            Go(phone, target);
        }
    }

    /// <summary>The person tapped a notification, or a button that opens the app.</summary>
    /// <param name="note">Where it leads.</param>
    /// <returns>Ends when the way is kept; the app goes there by itself.</returns>
    internal async Task Tapped(PhoneNote note)
    {
        if (await ComputerOf(note.Install).ConfigureAwait(true) is { } computer)
        {
            Keep(PendingNavigation.For(computer, note, _ports.Clock.GetUtcNow()));
        }
        else
        {
            _phone?.Notice(note.Reply is { } reply ? $"{PhoneLabels.NoticeUnknown} You wrote: {reply}" : PhoneLabels.NoticeUnknown);
        }
    }

    /// <summary>The person typed a reply in a notification.</summary>
    /// <param name="note">What it answers.</param>
    /// <param name="action">The button: one of <see cref="NoticeCategories"/>.</param>
    /// <param name="text">The reply.</param>
    /// <returns>Ends when Sindri took it, or when the reply is kept and the person told. Within <see cref="ReplyWithin"/> and the time iOS needs for a notice.</returns>
    internal async Task Replied(PhoneNote note, string action, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var computer = await ComputerOf(note.Install).ConfigureAwait(true);
        if (computer is { } known && Request(note, action, text, known) is { } request && await Sent(request).ConfigureAwait(true))
        {
            return;
        }

        var kept = note with { Reply = text.Length <= PhoneNote.ReplyMax ? text : text[..PhoneNote.ReplyMax] };
        if (computer is { } there)
        {
            Keep(PendingNavigation.For(there, kept with { Reply = text }, _ports.Clock.GetUtcNow()));
        }

        await _ports.Notices.ReplyNotSent(kept.Fields()).ConfigureAwait(true);
    }

    /// <summary>Whether the person already looks at what a notification is about.</summary>
    internal async Task<bool> Covers(PhoneNote note) =>
        _phone is { } phone && await ComputerOf(note.Install).ConfigureAwait(true) is { } computer && phone.Covers(computer, PendingNavigation.TabOf(note));

    /// <inheritdoc />
    public void Dispose() => _runner.Dispose();

    // why: the button and the kind must agree. A risky question has no reply button, and one that says it has is refused here too.
    private static IntentRequest? Request(PhoneNote note, string action, string text, ComputerId computer) => (note.Category, action) switch
    {
        (NoticeCategories.NeedsYou, NoticeCategories.ReplyAgent) when note.Target is { } card =>
            new IntentRequest("AnswerNeedsYou") { ComputerId = computer.Value, RowId = card, Text = text, SeenAt = note.At },
        (NoticeCategories.MateUpdate, NoticeCategories.ReplyMate) => new IntentRequest("TellMate") { ComputerId = computer.Value, Text = text },
        _ => null,
    };

    private async Task<bool> Sent(IntentRequest request)
    {
        _dispatcher.AllowUnlockedHeadlessMate = Book.Data.MateReplies;
        using var late = new CancellationTokenSource(ReplyWithin, _ports.Clock);
        try
        {
            // why WaitAsync too: iOS must get its answer in time, also when a read below doesn't end at the cancel
            var answer = await _dispatcher.DispatchAsync(request, late.Token).WaitAsync(ReplyWithin, _ports.Clock, CancellationToken.None).ConfigureAwait(true);
            return answer is { Ok: true, RequiresForeground: false };
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private void Keep(PendingNavigation target)
    {
        if (_phone is { } phone)
        {
            Go(phone, target);
        }
        else
        {
            _pending = target;
        }
    }

    private static void Go(PhoneViewModel phone, PendingNavigation target) => new PhoneCommand(() => phone.Navigate(target)).Execute(parameter: null);

    // One computer can be saved twice, under its name at home and on a VPN: the entry in use wins, then the last used one.
    internal async Task<ComputerId?> ComputerOf(InstallId install)
    {
        List<SavedComputer> paired = [];
        foreach (var saved in Book.Data.Computers)
        {
            if (await PairedWith(saved.Computer.Id).ConfigureAwait(true) == install)
            {
                paired.Add(saved);
            }
        }

        return paired.OrderByDescending(s => _phone?.Session.Current?.Id == s.Computer.Id)
            .ThenByDescending(static s => s.LastConnected)
            .FirstOrDefault()?.Computer.Id;
    }

    // Secrets that can't be read name no install.
    private async Task<InstallId?> PairedWith(ComputerId computer)
    {
        try
        {
            return (await _ports.Link.Secrets.Load(computer, CancellationToken.None).ConfigureAwait(true)).Paired?.Install;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
