using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>
/// The ssh link from this phone to one computer's Sindri. One object per computer; the view model reads <see cref="State"/> (the observer is told of
/// every change) and makes the calls. Calls end in a resting state: connected, waiting for the person to trust a host key, or failed. One call runs at a
/// time (a second one is refused with <c>AW-LINK-002</c>); <see cref="Disconnect"/> and <see cref="Resume"/> are always accepted.
/// </summary>
public sealed partial class ComputerLink
{
    private readonly Lock _lock = new();
    private readonly Computer _computer;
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
        (_computer, _ports, _environment) = (computer, ports, environment);
        _box = new LinkStateBox(computer.Id, environment.Observer);
        _dialer = new LinkDialer(computer, ports, environment, _box);
    }

    /// <summary>Gets the computer this link goes to.</summary>
    public Computer Computer => _computer;

    /// <summary>Gets where the link stands now.</summary>
    public LinkState State => _box.Current;

    /// <summary>Ends everything: stops the keeper, releases the session and the forward, and ends in <see cref="LinkState.Idle"/>. Cancels a call that runs.</summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The state, which is idle.</returns>
    public async ValueTask<Result<LinkState>> Disconnect(CancellationToken cancellationToken)
    {
        while (true)
        {
            await CancelRunning().ConfigureAwait(false);
            await ActiveCall().ConfigureAwait(false);
            var closed = await Operate(Close, cancellationToken).ConfigureAwait(false);
            if (closed.IsSuccess || closed.Error.Code != RemoteLinkErrors.Busy.Code)
            {
                return closed;
            }
        }
    }

    /// <summary>
    /// Tells the link the app is back in the foreground. A connected link probes at once and, when the session died while the phone slept, goes the same way
    /// as a drop: reconnecting, then connected again, maybe on another local port. It never pairs and never needs a password. In every other state it does nothing.
    /// </summary>
    /// <returns>The state now; the change follows through the observer.</returns>
    public LinkState Resume()
    {
        LinkKeeper? keeper;
        lock (_lock)
        {
            keeper = _keeper;
        }

        if (keeper is not null && _box.Current.Phase == LinkPhase.Connected)
        {
            keeper.Wake();
        }

        return _box.Current;
    }

    private bool KeeperRuns => _box.Current.Phase is LinkPhase.Connected or LinkPhase.Reconnecting;

    private async ValueTask<Result<LinkState>> Operate(Func<CancellationToken, ValueTask<Result<LinkState>>> body, CancellationToken caller)
    {
        var finished = false;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(caller);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            if (_busy)
            {
                return RemoteLinkErrors.Busy.With("another call on this computer's link is still running");
            }

            (_busy, _running, _active) = (true, cts, done.Task);
        }

        try
        {
            var result = await body(cts.Token).ConfigureAwait(false);
            finished = true;
            return result;
        }
        catch (OperationCanceledException)
        {
            finished = true;
            _pending = PendingCall.None;
            _box.Set(LinkState.Idle);
            return _box.Current;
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

    private async ValueTask<Result<LinkState>> Close(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await StopKeeper().ConfigureAwait(false);
        _pending = PendingCall.None;
        _box.Set(LinkState.Idle);
        return _box.Current;
    }

    private void StartKeeper(LiveLink live)
    {
        var stop = new CancellationTokenSource();
        var keeper = new LinkKeeper(_computer, _ports, _environment, _box, _dialer);
        var task = Task.Run(() => keeper.Run(live, stop.Token), CancellationToken.None);
        lock (_lock)
        {
            (_keeper, _keeperStop, _keeperTask) = (keeper, stop, task);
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
