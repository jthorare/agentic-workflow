using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The one computer the phone is busy with, and the one it is connected to. Another computer takes over only once it is connected; then the first one is let go.
/// It owns the order of password, fingerprint and key: the password leaves the form only in <see cref="SignInWithPassword"/> and <see cref="Trust"/>.
/// </summary>
#pragma warning disable CA1001 // why: the session lives as long as the app; every way out closes the links (Stop, StopAll, Disconnect)
internal sealed partial class LinkSession
#pragma warning restore CA1001
{
    private readonly ComputerLinks _links;
    private Computer? _up;
    private int _turn;

    // Every computer a password call runs for. A stopped call can still be on its way when the next one starts, so there may be two. Changed on the UI thread only.
    private volatile Computer[] _passwordsTo = [];

    /// <summary>The session over the links. Build it on the UI thread.</summary>
    /// <param name="ports">The head's ports.</param>
    internal LinkSession(PhonePorts ports)
    {
        _links = new ComputerLinks(ports.Link, new LinkEnvironment(new LinkRelay { Listener = OnLink, Before = OnStep }, ports.Clock, ports.DeviceName));
    }

    /// <summary>Gets or sets who is told that a computer's link moved.</summary>
    internal Action<ComputerId>? Listener { get; set; }

    /// <summary>Gets or sets who saves that this phone's key may be on a computer. Told on the link's thread, before the key is written.</summary>
    internal Action<ComputerId>? KeyGoes { get; set; }

    /// <summary>Gets or sets who saves that a computer gets a password. Told on the link's thread, before the password is sent.</summary>
    internal Action<ComputerId>? PasswordGoes { get; set; }

    /// <summary>Gets the password the form holds.</summary>
    internal OneTimePassword Password { get; } = new();

    /// <summary>Gets the computer the phone is busy with, or null.</summary>
    internal Computer? Current { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="Current"/> was connected since the person last picked it, so its tabs stay up while it reconnects.</summary>
    internal bool WasConnected { get; private set; }

    /// <summary>Gets a value indicating whether the last sign-in to <see cref="Current"/> started with a password.</summary>
    internal bool StartedWithPassword { get; private set; }

    /// <summary>Gets a value indicating whether a password sign-in is under way and the computer doesn't take the key yet.</summary>
    internal bool IsSigningInWithPassword { get; private set; }

    /// <summary>Gets where the current computer's link stands.</summary>
    internal LinkState State => Current is { } computer ? StateOf(computer.Id) : LinkState.Idle;

    /// <summary>Tells where a computer's link stands.</summary>
    /// <param name="computer">Which computer.</param>
    /// <returns>The state; idle when it has no link yet.</returns>
    internal LinkState StateOf(ComputerId computer) => _links.Find(computer)?.State ?? LinkState.Idle;

    /// <summary>The person picked a computer. No call is made.</summary>
    /// <param name="computer">Which computer.</param>
    internal void Pick(Computer computer)
    {
        (Current, StartedWithPassword, IsSigningInWithPassword) = (computer, false, false);
        _wanted = null;

        // why: a first computer that is lost is let go by this pick; one that is up stays until the new one is
        if (_up?.Id != computer.Id && Up is null)
        {
            _up = null;
        }
        WasConnected = IsUp(StateOf(computer.Id));
    }

    /// <summary>Connects the current computer with this phone's key; one that is up already stays as it is.</summary>
    /// <returns>Ends when the link rests.</returns>
    internal Task Connect() => IsUp(State) ? Task.CompletedTask : Call(static (link, token) => link.Connect(token));

    /// <summary>
    /// Signs the current computer in with the form's password, to put this phone's key on it. A computer whose host key isn't known yet stops at the
    /// fingerprint question before the password is sent: it stays in the form until <see cref="Trust"/>.
    /// </summary>
    /// <returns>Ends when the link rests.</returns>
    internal async Task SignInWithPassword()
    {
        (StartedWithPassword, IsSigningInWithPassword) = (true, true);
        await SendPassword().ConfigureAwait(true);
    }

    /// <summary>The fingerprint matches. Goes on with the sign-in that asked.</summary>
    /// <returns>Ends when the link rests.</returns>
    internal async Task Trust()
    {
        var turn = _turn;
        await Call(static (link, token) => link.TrustHostKey(token)).ConfigureAwait(true);
        if (turn == _turn && IsSigningInWithPassword)
        {
            await SendPassword().ConfigureAwait(true);
        }
    }

    /// <summary>Starts Sindri on the computer, then connects.</summary>
    /// <returns>Ends when the link rests.</returns>
    internal Task StartSindri() => Call(static (link, token) => link.StartSindri(token));

    /// <summary>Pairs this phone again, then connects.</summary>
    /// <returns>Ends when the link rests.</returns>
    internal Task PairAgain() => Call(static (link, token) => link.PairAgain(token));

    /// <summary>Forgets the saved identity that can't be read, then connects as to a new computer.</summary>
    /// <returns>Ends when the link rests.</returns>
    internal Task CheckFingerprintAgain() => Call(static (link, token) => link.CheckFingerprintAgain(token));

    /// <summary>Takes the other Sindri install that answers, then connects.</summary>
    /// <returns>Ends when the link rests.</returns>
    internal Task UseNewInstall() => Call(static (link, token) => link.TrustComputerChange(token));

    /// <summary>The person stopped: the password is gone and the current computer's link is closed. Another computer that is connected stays connected.</summary>
    /// <returns>Ends when the link is idle.</returns>
    internal async Task Stop()
    {
        var stopped = Current;
        ForgetPassword();
        (Current, WasConnected) = (null, false);
        if (stopped is not null)
        {
            await Disconnect(stopped.Id).ConfigureAwait(true);
        }
    }

    /// <summary>The app locked: the password is gone and every link is closed. <see cref="Resume"/> brings the connected one back.</summary>
    /// <returns>Ends when the links are idle.</returns>
    internal async Task StopAll()
    {
        ForgetPassword();
        _wanted = ToDial;   // read before the links close: one may have connected since the app left
        foreach (var removal in _removals)
        {
            removal.Stopped = true;
        }

        await _links.DisconnectAll().ConfigureAwait(true);
    }

    /// <summary>Finds a computer's link, for a test.</summary>
    /// <param name="computer">Which computer.</param>
    /// <returns>The link, or null when it has none yet.</returns>
    internal ComputerLink? LinkOf(ComputerId computer) => _links.Find(computer);

    /// <summary>Probes a computer's live link now.</summary>
    /// <param name="computer">Which computer.</param>
    internal void CheckNow(ComputerId computer) => _links.Find(computer)?.CheckNow();

    /// <summary>The person tapped "Try again" while a link is being made again: its next try is made now.</summary>
    /// <param name="computer">Which computer.</param>
    /// <returns>Ends when that try has.</returns>
    internal Task DialNow(ComputerId computer) => _links.Find(computer)?.DialNow() ?? Task.CompletedTask;

    /// <summary>Closes a computer's link, whatever it does.</summary>
    /// <param name="computer">Which computer.</param>
    /// <returns>Ends when the link is idle.</returns>
    internal async Task Disconnect(ComputerId computer)
    {
        if (_up?.Id == computer)
        {
            _up = null;
        }

        if (_wanted?.Id == computer)
        {
            _wanted = null;
        }

        await Close(computer).ConfigureAwait(true);
    }

    private static bool IsUp(LinkState state) => state.Phase is LinkPhase.Connected or LinkPhase.CheckingLink or LinkPhase.Reconnecting;

    // The first call may stop at the fingerprint question, so the form keeps the password until the link is past it; OnLink and the end of the call take it.
    private async Task SendPassword()
    {
        if (Password.Peek() is not { } password || Current is not { } computer)
        {
            IsSigningInWithPassword = false;
            return;
        }

        var turn = _turn;
        _passwordsTo = [.. _passwordsTo, computer];
        try
        {
            await Call((link, token) => link.InstallKey(password, token)).ConfigureAwait(true);
        }
        finally
        {
            // One entry only: the same computer is in twice when the person tried again before this call ended.
            var ended = Array.IndexOf(_passwordsTo, computer);
            _passwordsTo = [.. _passwordsTo.Where((_, i) => i != ended)];
        }

        if (turn == _turn && State.Phase != LinkPhase.CheckingHostKey)
        {
            ForgetPassword();
        }
    }

    private async Task Call(Func<ComputerLink, CancellationToken, ValueTask<Result<LinkState>>> call)
    {
        if (Current is not { } computer)
        {
            return;
        }

        var link = _links.For(computer);
        if (link.IsError)
        {
            // The person edited a computer whose old link still runs: close that one first.
            await Disconnect(computer.Id).ConfigureAwait(true);
            if (_away)
            {
                return;   // the app left while the old link closed: nothing new is dialled
            }

            link = _links.For(computer);
        }

        if (link.IsSuccess)
        {
            _ = await call(link.Value, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void ForgetPassword()
    {
        _turn++;
        IsSigningInWithPassword = false;
        Password.Clear();
    }

    // The link signs in with the password from the moment the host key is trusted, and writes the key in the step after that. Both are saved first: the app can
    // be killed in between.
    private void OnStep(ComputerId id, LinkPhase phase)
    {
        if (phase == LinkPhase.InstallingKey)
        {
            KeyGoes?.Invoke(id);
        }
        else if (phase == LinkPhase.SigningIn && Array.Exists(_passwordsTo, c => c.Id == id))
        {
            PasswordGoes?.Invoke(id);
        }
    }

    private void OnLink(ComputerId id)
    {
        var state = StateOf(id);
        if (Current is { } current && current.Id == id)
        {
            FollowPassword(state.Phase);
            if (IsUp(state))
            {
                TakeOver(current);
            }
        }

        Listener?.Invoke(id);
    }

    // The key is on the computer, or the sign-in is over: nothing needs the password any more.
    private void FollowPassword(LinkPhase phase)
    {
        if (!IsSigningInWithPassword)
        {
            return;
        }

        if (phase is LinkPhase.InstallingKey or LinkPhase.Failed)
        {
            Password.Clear();
        }
        else if (phase is LinkPhase.CheckingSindri or LinkPhase.OpeningPort or LinkPhase.Pairing or LinkPhase.Connected or LinkPhase.CheckingLink or LinkPhase.Reconnecting)
        {
            ForgetPassword();
        }
    }

    private void TakeOver(Computer computer)
    {
        WasConnected = true;
        var before = _up;
        _up = computer;

        // why: a late word can arrive after the lock began to close the links, and then what the lock stored is what the unlock dials
        if (!_away)
        {
            _wanted = null;
        }

        if (before is not null && before.Id != computer.Id)
        {
            // Not waited for: the new computer is up, and closing the old link only ever ends in idle.
            _ = _links.Do(before.Id, static (link, _) => link.Disconnect(), CancellationToken.None).AsTask();
        }
    }
}
