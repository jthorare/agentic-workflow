using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Which screen shows behind the lock: one the person opened (the list, the form, a question), or the link's own. Every way into and out of the form empties
/// its password.
/// </summary>
internal sealed partial class PhoneScreens
{
    private readonly IReadOnlyList<PhoneTabKind> _tabs;
    private readonly PhonePorts _ports;
    private readonly PhoneBook _book;
    private readonly LinkSession _session;
    private readonly LinkScreens _link;
    private readonly ComputersViewModel _computers;
    private ObservableObject? _opened;

    /// <summary>The screens, starting at the list.</summary>
    /// <param name="ports">The head's ports.</param>
    /// <param name="book">The saved computers.</param>
    /// <param name="session">The link.</param>
    /// <param name="openLock">Opens the lock's settings.</param>
    /// <param name="tabs">The tabs of a connected computer.</param>
    internal PhoneScreens(PhonePorts ports, PhoneBook book, LinkSession session, Action openLock, IReadOnlyList<PhoneTabKind> tabs)
    {
        (_ports, _book, _session, _tabs) = (ports, book, session, tabs);
        _link = new LinkScreens(session, new LinkTaps(Stop, Trust, () => Go(_session.Connect), Act, ShowComputers, () => _ports.System.AsksForLocalNetwork, () => _ports.System.HasNetwork, Sent, Pages, Live, ports.Clock));
        _computers = new ComputersViewModel(Add, Fill, openLock, SeenSetAside, OpenNotices);
        Notices = new NoticeSender(ports, book, session) { Listener = NoticesMoved };
        (_session.Listener, _session.KeyGoes, _session.PasswordGoes) = (OnLink, _book.NoteKeyMayBeThere, _book.NotePasswordGoes);
        _session.NotSaved = computer => ShowNotSaved(computer, () => TryAgain(computer));
        ShowComputers();
        _ = ShowNotices();
    }

    private LiveReads Live(Computer computer, Func<Uri> address, Func<Task<long>> readAll) =>
        new(Sindri(computer), address, _ports.Clock, readAll);

#pragma warning disable CA2000 // why: nothing under this client needs disposing, see RemoteSindri.Watched
    private SindriApiClient Sindri(Computer computer) => RemoteSindri.Client(
        RemoteSindri.Watched(_ports.Sindri ?? RemoteSindri.Shared, () => _session.CheckNow(computer.Id)), _ports.Link.Secrets, computer.Id, _ports.Clock, () => NameOf(computer));
#pragma warning restore CA2000

    private string NameOf(Computer computer) => _book.Find(computer.Id)?.Computer.Name ?? computer.Name;

    /// <summary>The phone has another network: the words that depend on it are said again, also when the link stays as it is.</summary>
    internal void NetworkChanged() => _link.NetworkChanged();

    /// <summary>The app is back on the screen.</summary>
    internal void Returned()
    {
        _link.Away(away: false);
        _ = ShowNotices();
    }

    private List<PhonePage> Pages(Computer computer, Func<Uri> address, Action<PhonePage> show)
    {
        var writes = _book.Writes ?? new LateWrites(_ports.Clock);
        var context = new PhoneTabContext(
            computer, Sindri(computer), address, _ports.Lock, _ports.Link.Secrets, _ports.Clock, show)
        {
            Name = () => NameOf(computer),
            Prompt = new(
                () => _book.Find(computer.Id)?.StartPrompt ?? string.Empty,
                text => _book.NoteStartPrompt(computer.Id, text),
                () => _book.Find(computer.Id)?.StartSent,
                sent => _book.NoteStartSent(computer.Id, sent))
            {
                Flush = _book.Flush,
            },
            Writes = writes,
            ChatFolder = _ports.Store.ChatFolder,
            Uses24HourClock = () => _ports.System.Uses24HourClock,
            Announce = words => Voice.Say(words, urgent: false),
        };
        List<PhonePage> pages = [.. _tabs.Select(kind => new PhonePage(kind.Label, kind.Make(context), kind.View) { Icon = kind.Icon, Beside = kind.Beside })];
        context.BringUp = model => pages.Where(p => ReferenceEquals(p.Model, model)).ToList().ForEach(show);
        context.NeedsYou.Show = () => pages.Where(p => ReferenceEquals(p.Model, context.NeedsYou.Tab)).ToList().ForEach(show);
        return pages;
    }

    /// <summary>Gets what speaks to a person who uses VoiceOver.</summary>
    internal required PhoneVoice Voice { get; init; }

    /// <summary>Gets what says whether the app is on the screen and unlocked.</summary>
    internal required Func<bool> InFront { get; init; }

    /// <summary>Gets or sets who is told that another screen shows.</summary>
    internal Action? Listener { get; set; }

    /// <summary>Gets the screen.</summary>
    internal ObservableObject Screen => _opened ?? _link.Screen ?? _computers;

    /// <summary>Shows the list.</summary>
    internal void ShowComputers()
    {
        _session.Password.Clear();
        (_toNeedsYou, _computers.TapLine) = (null, string.Empty);
        Fill();
        Open(_computers);
    }

    /// <summary>Shows a screen over everything else.</summary>
    /// <param name="screen">The screen.</param>
    internal void Open(ObservableObject screen)
    {
        _opened = screen;
        Changed();
    }

    /// <summary>The app left: a password that is typed or under way is gone. A sign-in that was using it is stopped, and its form waits with the other fields filled.</summary>
    /// <returns>Ends when the sign-in stopped.</returns>
    internal async Task Leave()
    {
        _toNeedsYou = null;   // a tap counts for the visit it was made in
        _link.Away(away: true);
        _session.Password.Clear();
        if (_session is { IsSigningInWithPassword: true, Current: { } computer })
        {
            ShowForm(FormMode.Password, computer);
            await _session.Stop().ConfigureAwait(true);
        }
    }

    /// <summary>The lock closed every link: a screen that followed one that was never up has nothing to show any more.</summary>
    internal void Locked()
    {
        if (_opened is null && !_session.WasConnected)
        {
            ShowComputers();
        }
    }

    private void Fill() => _computers.Show([.. _book.Data.Computers.Select(Row)], PhoneLabels.LockAfter(_book.Data.LockOn && _ports.Lock.IsAvailable, _book.Data.LockAfter), _book.Data.SetAside, NoticesLine());

    private void SeenSetAside()
    {
        _book.SeenSetAside();
        Fill();
    }

    private ComputerRow Row(SavedComputer saved)
    {
        var (line, tone) = ComputerLine.For(saved, _session.StateOf(saved.Computer.Id), _ports.Clock.GetLocalNow(), _ports.System.DayBeforeMonth);
        return new ComputerRow(saved.Computer.Name, line, tone, new PhoneCommand(() => Tap(saved)));
    }

    private Task Tap(SavedComputer saved)
    {
        if (_computers.IsEditing)
        {
            ShowForm(FormMode.Edit, saved.Computer);
            return Task.CompletedTask;
        }

        if (!saved.HasKey)
        {
            ShowForm(FormMode.Password, saved.Computer);
            return Task.CompletedTask;
        }

        return Start(saved.Computer, _session.Connect);
    }

    private Task Start(Computer computer, Func<Task> call)
    {
        _computers.TapLine = string.Empty;
        _session.Pick(computer);
        return Go(call);
    }

    // Shows the link's screen, makes one call and, when that ended with nothing to show, goes back to the list.
    private async Task Go(Func<Task> call)
    {
        _opened = null;
        _link.Restart();
        Follow();
        await call().ConfigureAwait(true);
        Follow();
        if (_opened is null && !_session.WasConnected && _session.State.Phase == LinkPhase.Idle)
        {
            ShowComputers();
        }
    }

    private void Follow()
    {
        _link.Follow(Listener);
        ShowTapped();
        Changed();
    }

    // why: a page that was opened over the computer's tabs hides them, and they read on until they are told
    private void Changed()
    {
        _link.Cover(_opened is not null);
        Listener?.Invoke();
    }

    private async Task Stop()
    {
        ShowComputers();
        await _session.Stop().ConfigureAwait(true);
        Fill();
    }

    private void OnLink(ComputerId id)
    {
        var state = _session.StateOf(id);
        if (state.Phase == LinkPhase.Connected)
        {
            _book.NoteConnected(id, _ports.Clock.GetUtcNow());
        }
        else if (KeyWorks(state) is { } works)
        {
            _book.NoteKey(id, works);
            if (state.InstallChange?.Now is { } other)
            {
                _book.NoteKeyOnInstall(id, other);
            }
        }

        Notices.Follow(id, state.Phase);
        Fill();
        Follow();
    }

    private PasswordTrace Sent(Computer computer) => (_book.Find(computer.Id)?.PasswordWentOut, _session.StartedWithPassword) switch
    {
        (true, true) => PasswordTrace.Sent,
        (true, false) => PasswordTrace.MaybeSent,
        _ => PasswordTrace.None,
    };

    // What a link's state proves about this phone's key on the computer, or null.
    private static bool? KeyWorks(LinkState state) => state switch
    {
        { Phase: LinkPhase.CheckingSindri or LinkPhase.OpeningPort or LinkPhase.Pairing } => true,
        { Failure: LinkFailure.KeyRejected } => false,
        { Failure: LinkFailure.KeyRejectedAfterInstall or LinkFailure.SindriNotInstalled or LinkFailure.SindriNotRunning or LinkFailure.RemoteOff or LinkFailure.PortClosed or LinkFailure.SindriStarting } => true,
        { Failure: LinkFailure.ComputerChanged or LinkFailure.AccessEnded or LinkFailure.ForwardingRefused } => true,
        _ => null,
    };
}
