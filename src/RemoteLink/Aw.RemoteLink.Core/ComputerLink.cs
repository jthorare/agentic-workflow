using System.Security.Cryptography;
using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>
/// The ssh link from this phone to one computer's Sindri. One object per computer; the view model reads <see cref="State"/> (the observer is told of
/// every change) and makes the calls. Calls end in a resting state: connected, waiting for the person to trust a host key, or failed. One call runs at a
/// time (a second one is refused with 'AW-LINK-002'); <see cref="Disconnect"/> and <see cref="Resume"/> are always accepted.
/// Disposing it is a <see cref="Disconnect"/>.
/// </summary>
public sealed partial class ComputerLink : IAsyncDisposable
{
    private readonly Lock _lock = new();
    private readonly LinkPorts _ports;
    private readonly LinkEnvironment _environment;
    private readonly LinkStateBox _box;
    private readonly LinkDialer _dialer;
    private bool _busy;
    private Task _active = Task.CompletedTask;
    private CancellationTokenSource? _running;
    private LinkKeeper? _keeper;
    private CancellationTokenSource? _keeperStop;
    private Task _keeperTask = Task.CompletedTask;
    private Task _resumed = Task.CompletedTask;
    private int _resumedAt;
    private int _closes;
    private PendingCall _pending;

    /// <summary>Makes the link of one computer. It does nothing until <see cref="Connect"/>.</summary>
    /// <param name="computer">The computer, already checked.</param>
    /// <param name="ports">The ports.</param>
    /// <param name="environment">The observer, the clock and the device name.</param>
    public ComputerLink(Computer computer, LinkPorts ports, LinkEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(computer);
        ArgumentNullException.ThrowIfNull(ports);
        ArgumentNullException.ThrowIfNull(environment);
        (Computer, _ports, _environment) = (computer, ports, environment);
        _box = new LinkStateBox(computer.Id, environment.Observer);
        _dialer = new LinkDialer(computer, ports, environment, _box);
    }

    /// <summary>Gets the computer this link goes to.</summary>
    public Computer Computer { get; }

    /// <summary>Gets where the link stands now.</summary>
    public LinkState State => _box.Current;

    /// <summary>Ends everything: stops the keeper, releases the session and the forward, and ends in <see cref="LinkState.Idle"/>. Cancels a call that runs. It can't be cancelled itself, so idle always means that nothing is left open.</summary>
    /// <returns>The state, which is idle.</returns>
    public async ValueTask<Result<LinkState>> Disconnect()
    {
        lock (_lock)
        {
            _closes++;
        }

        while (true)
        {
            await CancelRunning().ConfigureAwait(false);
            await ActiveCall().ConfigureAwait(false);
            var closed = await Operate(_ => Close(), CancellationToken.None).ConfigureAwait(false);
            if (closed.IsSuccess || closed.Error.Code != RemoteLinkErrors.Busy.Code)
            {
                return closed;
            }
        }
    }

    /// <summary>
    /// Connects as <see cref="Connect"/> does and never pairs: for a connect that no person asked for, such as saved computers when the app starts. Without a
    /// credential it ends as <see cref="LinkFailure.AccessEnded"/>, and a host key that is not pinned ends it without a question.
    /// </summary>
    /// <param name="cancellationToken">Ends the call; it ends in idle with nothing left open.</param>
    /// <returns>The state the call ended in, or the refusal when another call runs.</returns>
    public ValueTask<Result<LinkState>> ConnectWithoutPairing(CancellationToken cancellationToken) =>
        Operate(token => KeeperRuns ? Resting() : DialWithKey(pairAgain: false, afterInstall: false, token, mayPair: false), cancellationToken);

    /// <summary>
    /// Tells the link the app leaves the screen. iOS may freeze the app from here on, and a frozen session can die without a word, so a connected link turns into
    /// <see cref="LinkPhase.CheckingLink"/>. Nothing closes. Until <see cref="Resume"/> nothing is probed and nothing ends connected.
    /// </summary>
    /// <returns>The state now.</returns>
    public LinkState Suspend()
    {
        _box.Suspend();
        return _box.Current;
    }

    /// <summary>
    /// Tells the link that a call through it was refused, so the next probe starts at once. The probe decides what it means: only its own refused check ends the
    /// link with <see cref="LinkFailure.AccessEnded"/>. A probe that finds nothing counts as one miss, as on the timer. With no link up it does nothing.
    /// </summary>
    public void CheckNow()
    {
        LinkKeeper? keeper;
        lock (_lock)
        {
            keeper = _keeper;
        }

        keeper?.Wake();
    }

    /// <summary>Tells the link that the phone has another network. A live link is in doubt from here on, as after a return.</summary>
    /// <returns>The state now.</returns>
    public LinkState NetworkChanged() => throw new NotSupportedException();

    /// <summary>
    /// Tells the link the app is back on the screen. What was proven before this call is old, so a connected link reads <see cref="LinkPhase.CheckingLink"/> until a
    /// new probe ends. The probe starts at once. When the session died while the phone slept, the link goes the same way as a drop: reconnecting, then
    /// connected again, maybe on another local port. From idle, and after <see cref="LinkFailure.ConnectionLost"/>, it dials again in the background when a device
    /// credential is stored; with none stored, idle stays idle. It never pairs and never needs a password. In every other state it does nothing.
    /// A caller that disconnects when the app locks awaits that <see cref="Disconnect"/> before it resumes.
    /// </summary>
    /// <returns>The state now; the change follows through the observer.</returns>
    public LinkState Resume()
    {
        _box.Resume();
        CheckNow();
        if (_box.Current is { Phase: LinkPhase.Idle } or { Phase: LinkPhase.Failed, Failure: LinkFailure.ConnectionLost })
        {
            StartConnectAgain();
        }

        return _box.Current;
    }

    // The dial that Resume starts runs in the background. The task is kept, and a failure ends in a Failed state, never unobserved. A Disconnect ends the dials
    // that were asked for before it, also one that has not begun yet; a Resume after that Disconnect starts its own.
    private void StartConnectAgain()
    {
        lock (_lock)
        {
            if (!_resumed.IsCompleted && _resumedAt == _closes)
            {
                return;
            }

            var (before, closes) = (_resumed, _closes);
            _resumedAt = closes;
            _resumed = Task.Run(
                async () =>
                {
                    await before.ConfigureAwait(false);
                    await BackgroundWork.Observe(async () => _ = await Operate(token => ResumeDial(closes, token), CancellationToken.None).ConfigureAwait(false), _box, "the dial after resume", CancellationToken.None).ConfigureAwait(false);
                },
                CancellationToken.None);
        }
    }

    private bool ClosedSince(int closes)
    {
        lock (_lock)
        {
            return _closes != closes;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _ = await Disconnect().ConfigureAwait(false);
        _keeperStop?.Dispose();
    }

    private bool KeeperRuns => _box.Current.Phase is LinkPhase.Connected or LinkPhase.CheckingLink or LinkPhase.Reconnecting;

    private async ValueTask<Result<LinkState>> Operate(Func<CancellationToken, ValueTask<Result<LinkState>>> body, CancellationToken caller)
    {
        var finished = false;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(caller);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!TryBegin(cts, done.Task))
        {
            return RemoteLinkErrors.Busy.With("another call on this computer's link is still running");
        }

        try
        {
            var result = await body(cts.Token).ConfigureAwait(false);
            finished = true;
            return result;
        }
        catch (Exception failure) when (failure is OperationCanceledException or CryptographicException)
        {
            finished = true;
            _pending = PendingCall.None;
            return Rest(Ended(failure, cts.IsCancellationRequested));
        }
        finally
        {
            if (!finished)
            {
                _box.Set(LinkState.Failed(LinkFailure.Other, "the link hit an unexpected error"));
            }

            lock (_lock)
            {
                (_busy, _running) = (false, null);
            }

            _ = done.TrySetResult();
        }
    }

    // Where a call that broke off leaves the link. The person sees why and can try again; nothing above this catches it.
    private static LinkState Ended(Exception failure, bool cancelled) => failure switch
    {
        CryptographicException => LinkState.Failed(LinkFailure.Other, LinkKeeper.KeyRefused(failure)),
        // Only the person or Disconnect cancels the call's token. Any other cancellation is a port's own timeout, and the person must see it.
        _ when cancelled => LinkState.Idle,
        _ => LinkState.Failed(LinkFailure.Other, $"a step of the connect gave up: {failure.Message}"),
    };

    private bool TryBegin(CancellationTokenSource running, Task active)
    {
        lock (_lock)
        {
            if (_busy)
            {
                return false;
            }

            (_busy, _running, _active) = (true, running, active);
            return true;
        }
    }

    private async ValueTask CancelRunning()
    {
        CancellationTokenSource? running;
        lock (_lock)
        {
            running = _running;
        }

        try
        {
            if (running is not null)
            {
                await running.CancelAsync().ConfigureAwait(false);
            }
        }
        catch (ObjectDisposedException)
        {
            // The call ended by itself between the lock and the cancel: nothing left to cancel.
        }
    }

    private Task ActiveCall()
    {
        lock (_lock)
        {
            return _active;
        }
    }

    private async ValueTask<Result<LinkState>> Close()
    {
        await StopKeeper().ConfigureAwait(false);
        _pending = PendingCall.None;
        _box.Set(LinkState.Idle);
        return _box.Current;
    }

    private void StartKeeper(LiveLink live)
    {
        var keeper = new LinkKeeper(Computer, _ports, _environment, _box, _dialer);
        lock (_lock)
        {
            _keeperStop = new CancellationTokenSource();
            var token = _keeperStop.Token;
            _keeper = keeper;
            _keeperTask = Task.Run(() => BackgroundWork.Observe(() => keeper.Run(live, token), _box, "the link keeper", token), CancellationToken.None);
        }
    }

    private async ValueTask StopKeeper()
    {
        CancellationTokenSource? stop;
        Task task;
        lock (_lock)
        {
            (stop, task) = (_keeperStop, _keeperTask);
            (_keeper, _keeperStop, _keeperTask) = (null, null, Task.CompletedTask);
        }

        if (stop is null)
        {
            return;
        }

        await stop.CancelAsync().ConfigureAwait(false);
        await task.ConfigureAwait(false);
        stop.Dispose();
    }
}
