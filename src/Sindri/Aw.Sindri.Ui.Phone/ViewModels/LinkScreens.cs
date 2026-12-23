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
    private HomeViewModel? _home;
    private bool _comparing;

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
    internal void Away(bool away) => _home?.Away(away);

    /// <summary>The person asked to see the old and the new fingerprint.</summary>
    internal void Compare() => (_drawn, _comparing) = (null, true);

    /// <summary>Makes the screen of where the link stands now.</summary>
    internal void Follow()
    {
        var state = _session.State;
        if (_session.Current is not { } computer || ReferenceEquals(state, _drawn))
        {
            return;
        }

        _drawn = state;
        Screen = ShowsTabs(state) ? Home(computer, state) : state switch
        {
            { Phase: LinkPhase.CheckingHostKey, HostKey: { } key } => Question(computer, key),
            { Phase: LinkPhase.Failed } => Failure(computer, state.Failure ?? LinkFailure.Other, state.Detail),
            _ => Connecting(computer, state.Phase),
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
            _home?.Away(away: true);
            // The port is read at each call: a reconnect may forward another one.
            Uri Forward() => RemoteSindri.Address(_session.State.LocalPort ?? 0);
            _home = new HomeViewModel(computer, _taps.Retry, _taps.Computers, _taps.NeedsYou(computer, Forward), _taps.Boards(computer, Forward), readAll => _taps.Live(computer, Forward, readAll), _taps.Wall(computer, Forward));
        }

        _home.Follow(state);
        return _home;
    }

    private ConnectingViewModel Connecting(Computer computer, LinkPhase phase)
    {
        var view = Screen as ConnectingViewModel ?? new ConnectingViewModel(computer, _taps.Stop);
        view.Follow(phase);
        return view;
    }

    private ObservableObject Question(Computer computer, HostKeySeen key) =>
        key.IsChanged && !_comparing
            ? Failure(computer, LinkFailure.HostKeyChanged, detail: null)
            : new FingerprintViewModel(computer, key, _taps.Trust, _taps.Stop);

    private FailureViewModel Failure(Computer computer, LinkFailure failure, string? detail) =>
        new(computer.Name, FailureText.For(failure, computer, detail, _taps.AsksForLocalNetwork(), _taps.Sent(computer)), _taps.Act, _taps.Computers);
}
