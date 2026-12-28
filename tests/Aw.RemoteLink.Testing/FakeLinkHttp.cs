using System.Globalization;
using Aw.Kernel;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Testing;

/// <summary>The HTTP side of the computer's Sindri, through the forward. It keeps a log of what it was asked and with which credential.</summary>
public sealed class FakeLinkHttp(FakeComputer computer, FakeStepGate gate) : ILinkHttp
{
    private readonly Lock _lock = new();
    private readonly List<string> _calls = [];
    private readonly List<string> _codesSeen = [];
    private readonly List<string> _credentialsSeen = [];
    private readonly HashSet<string> _valid = [];
    private int _issued;
    private readonly Dictionary<int, FakeHang> _hung = [];

    /// <summary>Gets or sets a value indicating whether anything answers through the forward.</summary>
    public bool Up { get; set; } = true;

    /// <summary>Gets or sets the process id the computer's Sindri answers with.</summary>
    public long Pid { get; set; } = 4242;

    /// <summary>Gets or sets the start epoch it answers with; another one means that it restarted.</summary>
    public long Epoch { get; set; } = 7;

    /// <summary>Gets or sets a value indicating whether the pair call is refused.</summary>
    public bool RefusePair { get; set; }

    /// <summary>Gets or sets a value indicating whether checks say that Sindri can't read its data.</summary>
    public bool CheckSaysDataUnreadable { get; set; }

    /// <summary>Gets or sets what a check says when it does not end access (a 403 or a 503): <see cref="CheckKind.Other"/> when set.</summary>
    public bool CheckSaysOther { get; set; }

    /// <summary>Gets or sets a value indicating whether the ready call breaks the contract: it throws a cancellation nobody asked for, as a bare HttpClient does on a timeout.</summary>
    public bool ThrowsOnTimeout { get; set; }

    /// <summary>Gets one line per call, such as 'ready:50001'.</summary>
    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_lock)
            {
                return [.. _calls];
            }
        }
    }

    /// <summary>Gets the pair codes the link sent.</summary>
    public IReadOnlyList<string> CodesSeen
    {
        get
        {
            lock (_lock)
            {
                return [.. _codesSeen];
            }
        }
    }

    /// <summary>Gets the credentials the link sent in checks.</summary>
    public IReadOnlyList<string> CredentialsSeen
    {
        get
        {
            lock (_lock)
            {
                return [.. _credentialsSeen];
            }
        }
    }

    /// <summary>Gets or sets a value indicating whether a check, or a held ready call, ends with its answer also after its caller cancelled, as a call that already has its answer does.</summary>
    public bool IgnoresCancellation { get; set; }

    /// <summary>Makes the tunnel on a port stand still: its ready call waits until the test says whether something answers.</summary>
    /// <param name="localPort">The port of the forward.</param>
    /// <returns>The hold.</returns>
    public FakeHang Hang(int localPort)
    {
        lock (_lock)
        {
            return _hung[localPort] = new FakeHang();
        }
    }

    /// <summary>Makes the computer forget every credential it issued: the next check answers 401.</summary>
    public void RevokeAll()
    {
        lock (_lock)
        {
            _valid.Clear();
        }
    }

    /// <inheritdoc />
    public async ValueTask<ReachedAnswer> Reached(int localPort, CancellationToken cancellationToken)
    {
        await gate.Pass(FakeStep.HttpReached, cancellationToken).ConfigureAwait(false);
        Log(string.Create(CultureInfo.InvariantCulture, $"ready:{localPort}"));
        FakeHang? hang;
        lock (_lock)
        {
            _ = _hung.Remove(localPort, out hang);
        }

        if (hang is not null && !await hang.Wait(IgnoresCancellation ? CancellationToken.None : cancellationToken).ConfigureAwait(false))
        {
            return ReachedAnswer.NoAnswer;
        }

        if (ThrowsOnTimeout)
        {
            throw new TaskCanceledException("the request timed out");
        }

        if (!Up)
        {
            return ReachedAnswer.NoAnswer;
        }

        return computer.ServesSomethingElse ? ReachedAnswer.NotSindri : new ReachedAnswer(ReachKind.Sindri, computer.Served ?? computer.Install);
    }

    /// <inheritdoc />
    public async ValueTask<Result<PairedDevice>> Pair(int localPort, PairCode code, string deviceName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        await gate.Pass(FakeStep.HttpPair, cancellationToken).ConfigureAwait(false);
        string credential;
        int number;
        lock (_lock)
        {
            _calls.Add(string.Create(CultureInfo.InvariantCulture, $"pair:{localPort}:{deviceName}"));
            _codesSeen.Add(code.Value);
            if (!Up || RefusePair)
            {
                return RemoteLinkErrors.PairRefused.With("the pair code was refused");
            }

            number = ++_issued;
            credential = string.Create(CultureInfo.InvariantCulture, $"credential-{number}");
            _ = _valid.Add(credential);
        }

        return new PairedDevice(new DeviceId(string.Create(CultureInfo.InvariantCulture, $"device-{number}")), new DeviceCredential(credential));
    }

    /// <inheritdoc />
    public async ValueTask<CheckAnswer> Check(int localPort, DeviceCredential credential, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credential);
        await gate.Pass(FakeStep.HttpCheckInFlight, CancellationToken.None).ConfigureAwait(false);
        await gate.Pass(FakeStep.HttpCheck, IgnoresCancellation ? CancellationToken.None : cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            _calls.Add(string.Create(CultureInfo.InvariantCulture, $"check:{localPort}"));
            _credentialsSeen.Add(credential.Value);
            if (!Up)
            {
                return new CheckAnswer(CheckKind.NoAnswer);
            }

            if (CheckSaysDataUnreadable)
            {
                return new CheckAnswer(CheckKind.DataUnreadable);
            }

            if (CheckSaysOther)
            {
                return new CheckAnswer(CheckKind.Other);
            }

            return _valid.Contains(credential.Value) ? new CheckAnswer(CheckKind.Ok, Pid, Epoch) : new CheckAnswer(CheckKind.Lost);
        }
    }

    private void Log(string call)
    {
        lock (_lock)
        {
            _calls.Add(call);
        }
    }
}
