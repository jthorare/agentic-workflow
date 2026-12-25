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
    private bool _redialing;
    private Redial _wanted;
    private int _closes;
    private bool _wasUp;   // a link was up and no person has started a new connect since: a failed dial after a return goes on as a reconnect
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
        _dialer = new LinkDialer(computer, ports, environment, _box, new DialPace(environment.Clock));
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
            _wanted = Redial.None;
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
        CryptographicException => LinkState.Failed(LinkFailure.Other, LinkKeeper.KeyRefused(failure)) with { KeyUnusable = true },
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
        _wasUp = true;
        Keep(NewKeeper(), live, lost: null);
    }

    private LinkKeeper NewKeeper() => new(Computer, _ports, _environment, _box, _dialer);

    private void Keep(LinkKeeper keeper, LiveLink? live, WatchEnd? lost)
    {
        lock (_lock)
        {
            _keeperStop = new CancellationTokenSource();
            var token = _keeperStop.Token;
            _keeper = keeper;
            _keeperTask = Task.Run(() => BackgroundWork.Observe(() => keeper.Run(live, lost, token), _box, "the link keeper", token), CancellationToken.None);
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
