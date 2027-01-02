using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Snapshots;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The screen of the computer the phone is busy with. It follows where the link stands and nothing else: connecting, the fingerprint, a failure or the tabs.</summary>
#pragma warning disable CA1001 // why: the wait's source is disposed when the page over the tabs goes; the screens live as long as the app
internal sealed class LinkScreens
#pragma warning restore CA1001
{
    /// <summary>How long a page may cover the tabs before their reads stop, so that a short look keeps the terminals and the person's place in them.</summary>
    private static readonly TimeSpan _glance = TimeSpan.FromSeconds(30);

    private readonly LinkSession _session;
    private readonly LinkTaps _taps;
    private LinkState? _drawn;
    private bool _drawnUp;
    private HomeViewModel? _home;
    private bool _comparing;
    private bool _away;
    private bool _covered;   // for longer than a glance
    private CancellationTokenSource? _wait;
    private bool _off;   // what the tabs were last told

    /// <summary>The screens over a session.</summary>
    /// <param name="session">The link.</param>
    /// <param name="taps">What their buttons do.</param>
    internal LinkScreens(LinkSession session, LinkTaps taps)
    {
        (_session, _taps) = (session, taps);
    }

    /// <summary>Gets the screen, or null before anything was connected.</summary>
    internal ObservableObject? Screen { get; private set; }

    /// <summary>A call starts: what an earlier one showed is over.</summary>
    internal void Restart() => (_drawn, Screen, _comparing) = (null, null, false);

    /// <summary>Stops or restarts the reads behind the tabs.</summary>
    /// <param name="away">True while the app is not on the screen.</param>
    internal void Away(bool away)
    {
        _away = away;
        TellTabs();
    }

    /// <summary>
    /// Stops the reads behind the tabs once another page has covered them for a while, as while the app is away: nobody sees what they would bring. Uncovered,
    /// they are told at once.
    /// </summary>
    /// <param name="covered">True while another page is up.</param>
    internal void Cover(bool covered)
    {
        _home?.IsCovered = covered;
        if (!covered)
        {
            _wait?.Cancel();
            _wait?.Dispose();
            (_wait, _covered) = (null, false);
        }
        else if (_home is not null && _wait is null)
        {
            // why: this is said again at each change of the link, and the wait goes on from where it is
            _wait = new CancellationTokenSource();
            _ = CoverAfterAGlance(_wait.Token);
        }

        TellTabs();
    }

    private async Task CoverAfterAGlance(CancellationToken ended)
    {
        await Task.Delay(_glance, _taps.Clock, ended).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (!ended.IsCancellationRequested)
        {
            _covered = true;
            TellTabs();
        }
    }

    // why: while the link moves to another computer, the tabs of this one can be stopped but are not started again
    private void TellTabs()
    {
        var off = Off(_home is { IsLive: true });
        if (off || _session.Current?.Id == _home?.Computer.Id)
        {
            Tell(off);
        }
    }

    // why: a link that is gone reads nothing anyway, and telling it "away" would take down the pictures and the count its banner keeps. A page over the tabs
    // already hides them, and its terminal stays.
    // Live is what the tabs hold, not what their link says now: they are not told of it while the person is on the way to another computer.
    private bool Off(bool live) => _away || (_covered && live && _home is { Sheet: null });

    private void Tell(bool off)
    {
        if (_home is not null && off != _off)
        {
            _off = off;
            _home.Away(off);
        }
    }

    /// <summary>How many questions wait on a computer, as its Needs You tab last read it.</summary>
    /// <param name="id">The computer.</param>
    /// <returns>The count, or null when none wait or its tabs aren't here.</returns>
    internal string? Waiting(ComputerId id) => _home?.Computer.Id == id
        ? _home.Pages.FirstOrDefault(static p => p.Id == PhoneTabId.NeedsYou)?.Model.Badge
        : null;

    /// <summary>Says the words of the tabs' banner again.</summary>
    internal void NetworkChanged() => _home?.Redraw();

    /// <summary>The person asked to see the old and the new fingerprint.</summary>
    internal void Compare() => (_drawn, _comparing) = (null, true);

    /// <summary>Takes down the pages of a computer that is being removed: one that is still up could write what goes with it again.</summary>
    /// <param name="id">The computer.</param>
    internal void Drop(ComputerId id)
    {
        if (_home?.Computer.Id == id)
        {
            _home.Drop();
            (_home, _drawn) = (null, null);
        }
    }

    /// <summary>The app locked: tabs that never had a link show only what was kept, and that is gone now.</summary>
    internal void Locked()
    {
        if (!_session.WasConnected && _session.Current is { } computer)
        {
            Drop(computer.Id);
        }
    }

    /// <summary>Makes the screen of where the link stands now.</summary>
    /// <param name="shown">Told when the tabs become the screen, before they hear of the link.</param>
    internal void Follow(Action? shown)
    {
        var state = _session.State;
        // A state can be drawn before the session heard of it: the same state is drawn again once the session counts the computer as connected.
        if (_session.Current is not { } computer || (ReferenceEquals(state, _drawn) && _session.WasConnected == _drawnUp))
        {
            return;
        }

        (_drawn, _drawnUp) = (state, _session.WasConnected);
        // This phone was removed: what it had read is gone too, so pairing again starts from nothing.
        if (state is { Phase: LinkPhase.Failed, Failure: LinkFailure.AccessEnded })
        {
            _taps.Snapshots.Wipe(computer.Id.Value);
            _home?.Drop();
            _home = null;
        }

        Screen = ShowsTabs(computer, state) ? Home(computer, Starting(state), shown) : state switch
        {
            { Phase: LinkPhase.CheckingHostKey, HostKey: { } key } => Question(computer, key),
            { Phase: LinkPhase.Failed } => Failure(computer, state.Failure ?? LinkFailure.Other, state.Detail),
            _ => Connecting(computer, state),
        };
    }

    // A computer that was connected, or whose last board is kept, has its tabs, dimmed, while the link is made or can't be reached. A question or any other stop
    // gets its own screen.
    private bool ShowsTabs(Computer computer, LinkState state) => (_session.WasConnected || ShowsKept(computer, state)) && state switch
    {
        { Phase: LinkPhase.CheckingHostKey } => false,
        { Phase: LinkPhase.Failed } => state.Failure is LinkFailure.ConnectionLost or LinkFailure.Unreachable or LinkFailure.ConnectionRefused,
        _ => true,
    };

    // why: a first sign-in and a pairing have steps to show, and what was kept before them is no longer this phone's to show
    private bool ShowsKept(Computer computer, LinkState state) =>
        !_session.StartedWithPassword && state.Phase is not (LinkPhase.InstallingKey or LinkPhase.Pairing)
        && _taps.Snapshots.Has<BoardsSnapshot>(computer.Id.Value);

    // why: the call starts right after the tabs come up, and "not connected" with a Retry would flash by
    private LinkState Starting(LinkState state) => !_session.WasConnected && state.Phase == LinkPhase.Idle ? LinkState.Reaching : state;

    private HomeViewModel Make(Computer computer)
    {
        // The port is read at each call: a reconnect may forward another one.
        Uri Forward() => RemoteSindri.Address(_session.StateOf(computer.Id).LocalPort ?? 0);
        var calls = _taps.Calls(computer);
        return new HomeViewModel(
            computer,
            _taps.Retry,
            _taps.Computers,
            show => _taps.Pages(computer, calls, Forward, show),
            readAll => _taps.Live(calls, Forward, readAll),
            new AwayBanner(_taps.HasNetwork, _taps.Clock, () => _session.DialNow(computer.Id), () => StartLost(computer.Id)));
    }

    private HomeViewModel Home(Computer computer, LinkState state, Action? shown)
    {
        if (_home?.Computer != computer)
        {
            _home?.Drop();
            _home = Make(computer);
            _off = false;
        }

        // why: off is told before the state and on after it, so that no read starts for a page nobody sees
        var off = Off(state.Phase == LinkPhase.Connected);   // the tabs haven't followed this state yet
        if (off)
        {
            Tell(off: true);
        }

        // why: a tab is measured by its view before it comes up, so the view has to be there first
        if (!ReferenceEquals(Screen, _home))
        {
            Screen = _home;
            shown?.Invoke();
            _home.IsCovered = false;   // before the state: the tabs are up again, and measured
        }

        _home.Follow(state);

        if (!off)
        {
            Tell(off: false);
        }

        return _home;
    }

    // why: the link refuses a start while it is being made again, so it is closed first
    private async Task StartLost(ComputerId id)
    {
        await _session.Disconnect(id).ConfigureAwait(true);

        // why: while it closed the person may have picked another computer, or the app may have left the screen
        if (_session.Current?.Id == id && !_session.IsAway)
        {
            await _taps.Act(FailureAction.StartSindri).ConfigureAwait(true);
        }
    }

    private ConnectingViewModel Connecting(Computer computer, LinkState state)
    {
        var view = Screen as ConnectingViewModel ?? new ConnectingViewModel(computer, _taps.Stop);
        view.Follow(state);
        return view;
    }

    private ObservableObject Question(Computer computer, HostKeySeen key) =>
        key.IsChanged && !_comparing
            ? Failure(computer, LinkFailure.HostKeyChanged, detail: null)
            : new FingerprintViewModel(computer, key, _taps.Trust, _taps.Stop);

    private FailureViewModel Failure(Computer computer, LinkFailure failure, string? detail) =>
        new(computer.Name, Words(computer, failure, detail), _taps.Act, _taps.Computers);

    private FailureCard Words(Computer computer, LinkFailure failure, string? detail) => failure == LinkFailure.Unreachable && !_taps.HasNetwork()
        ? FailureText.NoNetwork(_session.ConnectsByItself(computer))
        : FailureText.For(failure, computer, detail, _taps.AsksForLocalNetwork(), _taps.Sent(computer));
}
