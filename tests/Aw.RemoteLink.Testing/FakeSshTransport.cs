using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Testing;

/// <summary>
/// The ssh transport over a <see cref="FakeComputer"/>. It checks the host key through the trust callback, signs in by password or by a key that is in the
/// computer's 'authorized_keys', and keeps counters and logs so a test can say what was opened, what was disposed and what was sent.
/// </summary>
public sealed class FakeSshTransport(FakeComputer computer, FakeStepGate gate) : ISshTransport
{
    private readonly Lock _lock = new();
    private readonly Queue<SshOpenFailure?> _scripted = [];
    private readonly List<string> _commands = [];
    private readonly List<string> _signIns = [];
    private readonly List<int> _forwarded = [];
    private readonly List<FakeSshSession> _sessions = [];
    private int _nextPort = 50000;
    private int _sessionsDisposed;
    private int _forwardsOpened;
    private int _forwardsDisposed;
    private int _opens;
    private int _passwordUses;

    /// <summary>Gets or sets a value indicating whether a dispose of a session or forward never ends, as the real library's does after a drop.</summary>
    public bool HangOnDispose { get; set; }

    /// <summary>Gets or sets what a session's close waits for, so that a test can end it later.</summary>
    public Task? HoldDispose { get; set; }

    /// <summary>Gets or sets an exception every open throws, to prove that a failure in background work reaches the observer.</summary>
    public Exception? ThrowOnOpen { get; set; }

    /// <summary>Gets or sets the local port of the next forward, for a test that listens there itself; null counts up from 50001.</summary>
    public int? PortOfNextForward { get; set; }

    /// <summary>Gets how many opens were asked for, failed ones included.</summary>
    public int Opens => Volatile.Read(ref _opens);

    /// <summary>Gets how many sessions were opened.</summary>
    public int SessionsOpened
    {
        get
        {
            lock (_lock)
            {
                return _sessions.Count;
            }
        }
    }

    /// <summary>Gets how many session disposes were started.</summary>
    public int SessionsDisposed => Volatile.Read(ref _sessionsDisposed);

    /// <summary>Gets how many forwards were opened.</summary>
    public int ForwardsOpened => Volatile.Read(ref _forwardsOpened);

    /// <summary>Gets how many forward disposes were started.</summary>
    public int ForwardsDisposed => Volatile.Read(ref _forwardsDisposed);

    /// <summary>Gets how many times a password was sent.</summary>
    public int PasswordUses => Volatile.Read(ref _passwordUses);

    /// <summary>Gets every command string that ran, in order.</summary>
    public IReadOnlyList<string> Commands
    {
        get
        {
            lock (_lock)
            {
                return [.. _commands];
            }
        }
    }

    /// <summary>Gets the remote port of every forward that was opened, in order.</summary>
    public IReadOnlyList<int> ForwardedPorts
    {
        get
        {
            lock (_lock)
            {
                return [.. _forwarded];
            }
        }
    }

    /// <summary>Gets one line per sign-in: 'key:&lt;algorithm&gt;' or 'password'. Never the password.</summary>
    public IReadOnlyList<string> SignIns
    {
        get
        {
            lock (_lock)
            {
                return [.. _signIns];
            }
        }
    }

    /// <summary>Gets the sessions, in the order they opened.</summary>
    public IReadOnlyList<FakeSshSession> Sessions
    {
        get
        {
            lock (_lock)
            {
                return [.. _sessions];
            }
        }
    }

    /// <summary>Gets the last session.</summary>
    public FakeSshSession Current => Sessions[^1];

    /// <summary>Makes the next open fail with this failure (once per call; calls queue up).</summary>
    /// <param name="failure">The failure.</param>
    public void FailNextOpen(SshOpenFailure failure)
    {
        lock (_lock)
        {
            _scripted.Enqueue(failure);
        }
    }

    /// <summary>Lets the next open go through the normal checks; use it to put a scripted failure after it.</summary>
    public void PassNextOpen()
    {
        lock (_lock)
        {
            _scripted.Enqueue(item: null);
        }
    }

    /// <summary>Kills the link of the last session.</summary>
    /// <param name="reason">What the library would say.</param>
    public void Drop(string reason = "connection reset by peer") => Current.Drop(reason);

    /// <inheritdoc />
    public async ValueTask<SshOpenResult> Open(SshEndpoint endpoint, SshSignIn signIn, Func<HostKeyOffer, bool> trust, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signIn);
        ArgumentNullException.ThrowIfNull(trust);
        await gate.Pass(FakeStep.Open, cancellationToken).ConfigureAwait(false);
        _ = Interlocked.Increment(ref _opens);
        if (ThrowOnOpen is { } thrown)
        {
            throw thrown;
        }

        if (Refusal(endpoint, trust) is { } refused)
        {
            return SshOpenResult.Refused(refused);
        }

        if (SignInFailure(signIn) is { } rejected)
        {
            return SshOpenResult.Refused(rejected);
        }

        var session = new FakeSshSession(this, computer, gate);
        lock (_lock)
        {
            _sessions.Add(session);
        }

        return SshOpenResult.Opened(session);
    }

    internal void LogCommand(string command)
    {
        lock (_lock)
        {
            _commands.Add(command);
        }
    }

    internal FakeSshForward NewForward(int remotePort)
    {
        lock (_lock)
        {
            _forwarded.Add(remotePort);
        }

        _ = Interlocked.Increment(ref _forwardsOpened);
        var port = PortOfNextForward ?? Interlocked.Increment(ref _nextPort);
        PortOfNextForward = null;
        return new FakeSshForward(this, port);
    }

    internal void CountSessionDisposed() => _ = Interlocked.Increment(ref _sessionsDisposed);

    internal void CountForwardDisposed() => _ = Interlocked.Increment(ref _forwardsDisposed);

    private SshOpenFailure? Refusal(SshEndpoint endpoint, Func<HostKeyOffer, bool> trust)
    {
        lock (_lock)
        {
            if (_scripted.TryDequeue(out var scripted) && scripted is not null)
            {
                return scripted;
            }
        }

        if (endpoint.Port == FakeComputer.ClosedPort)
        {
            return new SshOpenFailure(SshOpenFailureKind.Refused, "connection refused");
        }

        if (!computer.Reachable)
        {
            return new SshOpenFailure(SshOpenFailureKind.TimedOut, "connect timed out");
        }

        return trust(computer.HostKey) ? null : new SshOpenFailure(SshOpenFailureKind.HostKeyRejected, "host key not trusted", computer.HostKey);
    }

    private SshOpenFailure? SignInFailure(SshSignIn signIn)
    {
        if (signIn.Password is { } password)
        {
            _ = Interlocked.Increment(ref _passwordUses);
            lock (_lock)
            {
                _signIns.Add("password");
            }

            if (!computer.PasswordsAllowed)
            {
                return new SshOpenFailure(SshOpenFailureKind.PasswordsNotAllowed, "no more authentication methods");
            }

            return password.Value == computer.Password ? null : new SshOpenFailure(SshOpenFailureKind.WrongPassword, "permission denied");
        }

        var signer = signIn.Signer as FakeKeySigner;
        lock (_lock)
        {
            _signIns.Add($"key:{signIn.Signer?.Algorithm}");
        }

        return signer is not null && computer.AuthorizedKeys?.Contains(signer.Base64, StringComparison.Ordinal) == true
            ? null
            : new SshOpenFailure(SshOpenFailureKind.KeyRejected, "permission denied (publickey)");
    }
}
