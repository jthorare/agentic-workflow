using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Snapshots;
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
        _link = new LinkScreens(session, new LinkTaps(
            Stop,
            Trust,
            () => Go(_session.Connect),
            Act,
            ShowComputers,
            () => _ports.System.AsksForLocalNetwork,
            () => _ports.System.HasNetwork,
            Sent,
            Calls,
            Pages,
            Live,
            book.Snapshots,
            ports.Clock));
        _computers = new ComputersViewModel(Add, Fill, openLock, SeenSetAside, OpenNotices);
        Notices = new NoticeSender(ports, book, session) { Listener = NoticesMoved };
        (_session.Listener, _session.KeyGoes, _session.PasswordGoes) = (OnLink, _book.NoteKeyMayBeThere, _book.NotePasswordGoes);
        ShowComputers();
        _ = ShowNotices();
    }

    private LiveReads Live(SindriApiClient api, Func<Uri> address, Func<Task<long>> readAll) =>
        new(api, address, _ports.Clock, readAll);

#pragma warning disable CA2000 // why: nothing under this client needs disposing, see RemoteSindri.Watched
    private SindriApiClient Calls(Computer computer) => RemoteSindri.Client(
        RemoteSindri.Watched(_ports.Sindri ?? RemoteSindri.Shared, () => Refused(computer.Id)), _ports.Link.Secrets, computer.Id, _ports.Clock, computer.Name);
#pragma warning restore CA2000

    // Called on the call's own thread. The refused credential is not sent again: the next call reads the one that is stored.
    private void Refused(ComputerId computer)
    {
        (_ports.Link.Secrets as KeptSecrets)?.Forget(computer);
        _session.CheckNow(computer);
    }

    /// <summary>The phone has another network: the words that depend on it are said again, also when the link stays as it is.</summary>
    internal void NetworkChanged() => _link.NetworkChanged();

    /// <summary>The app is back on the screen.</summary>
    internal void Returned()
    {
        _link.Away(away: false);
        _ = ShowNotices();
    }

    private List<PhonePage> Pages(Computer computer, SindriApiClient api, Func<Uri> address, Action<PhonePage> show)
    {
        var context = new PhoneTabContext(
            computer, api, address, _ports.Lock, _ports.Link.Secrets, _ports.Clock, show)
        {
            Prompt = new(
                () => _book.Find(computer.Id)?.StartPrompt ?? string.Empty,
                text => _book.NoteStartPrompt(computer.Id, text),
                () => _book.Find(computer.Id)?.StartSent,
                sent => _book.NoteStartSent(computer.Id, sent)),
            Boards = new(() => _book.Find(computer.Id)?.Boards ?? BoardPicks.None, picks => _book.NoteBoards(computer.Id, picks)),
            ChatFolder = _ports.Store.ChatFolder,
            Snapshots = new ComputerSnapshots(_book.Snapshots, computer.Id.Value),
        };
        List<PhonePage> pages = [.. _tabs.Select(kind => kind.Page(context))];
        pages.ForEach(p => p.Arrive = context.Arrive);
        context.Select = id => show(pages.Single(p => p.Id == id));
        context.BringUp = model => pages.Where(p => ReferenceEquals(p.Model, model)).ToList().ForEach(show);
        context.NeedsYou.Show = () => pages.Where(p => ReferenceEquals(p.Model, context.NeedsYou.Tab)).ToList().ForEach(show);
        return pages;
    }

    /// <summary>Gets or sets who is told that another screen shows.</summary>
    internal Action? Listener { get; set; }

    /// <summary>Gets the screen.</summary>
    internal ObservableObject Screen => _opened ?? _link.Screen ?? _computers;

    /// <summary>Shows the list.</summary>
    internal void ShowComputers()
    {
        _session.Password.Clear();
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
        _link.Locked();
        if (_opened is null && !_session.WasConnected)
        {
            ShowComputers();
        }
    }

    private void Fill() =>
        _computers.Show([.. _book.Data.Computers.Select(Row)],
        PhoneLabels.LockAfter(_book.Data.LockOn && _ports.Lock.IsAvailable, _book.Data
        .LockAfter), _book.Data.SetAside, NoticesLine());

    private void SeenSetAside()
    {
        _book.SeenSetAside();
        Fill();
    }

    private ComputerRow Row(SavedComputer saved)
    {
        var (address, status, tone) = ComputerLine.For(saved, _session.StateOf(saved.Computer.Id), _ports.Clock.GetLocalNow(), _ports.System.DayBeforeMonth);
        return new ComputerRow(saved.Computer.Name, address, status, tone, new PhoneCommand(() => Tap(saved)))
        {
            Waiting = tone == PhoneTone.Ok ? _link.Waiting(saved.Computer.Id) : null,
        };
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

    /// <summary>The app was opened: the computer that was connected last comes up with what its tabs showed then, and connects. Without that the list stays.</summary>
    /// <returns>Ends when the link rests.</returns>
    internal Task OpenLast()
    {
        var last = _book.Data.Computers.Where(static c => c is { HasKey: true, LastConnected: not null }).MaxBy(static c => c.LastConnected);
        return last is not null && ReferenceEquals(Screen, _computers) && _session.Current is null
            && _book.Snapshots.Has<BoardsSnapshot>(last.Computer.Id.Value)
            ? Start(last.Computer, _session.Connect)
            : Task.CompletedTask;
    }

    internal Task ConnectForNavigation(ComputerId id) => _book.Find(id) is { HasKey: true } saved
        ? Start(saved.Computer, _session.Connect)
        : Task.CompletedTask;

    private Task Start(Computer computer, Func<Task> call)
    {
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

        if (state.Failure == LinkFailure.AccessEnded)
        {
            _book.NoteAccessEnded(id);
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
        { Failure: LinkFailure.KeyRejectedAfterInstall or LinkFailure.SindriNotInstalled or LinkFailure.SindriNotRunning or LinkFailure.RemoteOff or LinkFailure.SindriStarting } => true,
        { Failure: LinkFailure.ComputerChanged or LinkFailure.AccessEnded or LinkFailure.ForwardingRefused } => true,
        _ => null,
    };
}
