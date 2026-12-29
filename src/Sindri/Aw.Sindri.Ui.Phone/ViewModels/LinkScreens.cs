using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The screen of the computer the phone is busy with. It follows where the link stands and nothing else: connecting, the fingerprint, a failure or the tabs.</summary>
internal sealed class LinkScreens
{
    private readonly LinkSession _session;
    private readonly LinkTaps _taps;
    private LinkState? _drawn;
    private bool _drawnUp;
    private HomeViewModel? _home;
    private bool _comparing;
    private bool _away;
    private bool _covered;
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
        _off = Off(_session.State);
        _home?.Away(_off);
    }

    /// <summary>Stops the reads behind the tabs while another page covers them, as while the app is away: nobody sees what they would bring.</summary>
    /// <param name="covered">True while another page is up.</param>
    internal void Cover(bool covered)
    {
        _covered = covered;
        // why: while the link moves to another computer, the tabs of this one stay as they were told last
        if (_session.Current?.Id == _home?.Computer.Id)
        {
            Tell(Off(_session.State));
        }
    }

    // why: a link that is gone reads nothing anyway, and telling it "away" would take down the pictures and the count its banner keeps. A page over the tabs
    // already hides them, and its terminal stays.
    private bool Off(LinkState state) => _away || (_covered && state.Phase == LinkPhase.Connected && _home is { Sheet: null });

    private void Tell(bool off)
    {
        if (_home is not null && off != _off)
        {
            _off = off;
            _home.Away(off);
        }
    }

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

    /// <summary>Makes the screen of where the link stands now.</summary>
    internal void Follow()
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
            _home?.Drop();
            _home = null;
        }

        Screen = ShowsTabs(state) ? Home(computer, state) : state switch
        {
            { Phase: LinkPhase.CheckingHostKey, HostKey: { } key } => Question(computer, key),
            { Phase: LinkPhase.Failed } => Failure(computer, state.Failure ?? LinkFailure.Other, state.Detail),
            _ => Connecting(computer, state),
        };
    }

    // A computer that was connected keeps its tabs, dimmed, while the link comes back or can't be reached. A question or any other stop gets its own screen.
    private bool ShowsTabs(LinkState state) => _session.WasConnected && state switch
    {
        { Phase: LinkPhase.CheckingHostKey } => false,
        { Phase: LinkPhase.Failed } => state.Failure is LinkFailure.ConnectionLost or LinkFailure.Unreachable or LinkFailure.ConnectionRefused,
        _ => true,
    };

    private HomeViewModel Home(Computer computer, LinkState state)
    {
        if (_home?.Computer != computer)
        {
            _home?.Drop();
            // The port is read at each call: a reconnect may forward another one.
            Uri Forward() => RemoteSindri.Address(_session.StateOf(computer.Id).LocalPort ?? 0);
            _home = new HomeViewModel(computer, _taps.Retry, _taps.Computers, show => _taps.Pages(computer, Forward, show), readAll => _taps.Live(computer, Forward, readAll), new AwayBanner(_taps.HasNetwork, _taps.Clock, () => _session.DialNow(computer.Id)));
            _off = false;
        }

        // why: off is told before the state and on after it, so that no read starts for a page nobody sees
        var off = Off(state);
        if (off)
        {
            Tell(off: true);
        }

        _home.Follow(state);
        if (!off)
        {
            Tell(off: false);
        }

        return _home;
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
