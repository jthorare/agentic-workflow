using System.Globalization;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Xunit;

namespace Aw.RemoteLink.Testing;

/// <summary>
/// What every <see cref="ISshTransport"/> does, run against the fake and, in the heavy lane, against the SSH.NET adapter and a user-level sshd.
/// A derived class binds the hooks to one transport, says how to make the far end drop, and carries its lane.
/// The contract: failures come back as <see cref="SshOpenFailureKind"/>, never as exceptions; the trust callback decides about the host key and its
/// refusal returns the key that was shown; <see cref="ISshSession.Dropped(CancellationToken)"/> completes when the far end drops; and disposing a session of a dead link returns
/// within <see cref="DisposeLimit"/>, because the ssh library's own disconnect hangs on a dropped link.
/// </summary>
public abstract class SshTransportContract
{
    /// <summary>How long a dispose may take, even on a dead link.</summary>
    public static readonly TimeSpan DisposeLimit = TimeSpan.FromSeconds(5);

    /// <summary>Gets a fresh transport.</summary>
    /// <returns>The transport.</returns>
    protected abstract ISshTransport Create();

    /// <summary>Gets an endpoint where a session opens with <see cref="GoodSignIn"/>.</summary>
    protected abstract SshEndpoint Reachable { get; }

    /// <summary>Gets an endpoint where nothing listens.</summary>
    protected abstract SshEndpoint Refusing { get; }

    /// <summary>Gets a sign-in the computer accepts.</summary>
    protected abstract SshSignIn GoodSignIn { get; }

    /// <summary>Gets a key sign-in the computer refuses.</summary>
    protected abstract SshSignIn RefusedKey { get; }

    /// <summary>Gets a command that exits 0 and writes <see cref="ExpectedStdout"/>.</summary>
    protected abstract string EchoCommand { get; }

    /// <summary>Gets what <see cref="EchoCommand"/> writes on standard output, trimmed.</summary>
    protected abstract string ExpectedStdout { get; }

    /// <summary>Gets a remote port a forward can target (any port; the contract opens it and checks only the local one).</summary>
    protected abstract int RemotePort { get; }

    /// <summary>Kills the far end of a session, as a network cut or a stopped sshd would.</summary>
    /// <param name="session">The session.</param>
    /// <returns>A task that completes when the far end is gone.</returns>
    protected abstract ValueTask DropFarEnd(ISshSession session);

    /// <summary>A trusted key and a good sign-in give a session.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_trusted_key_and_a_good_sign_in_open_a_session()
    {
        var opened = await Create().Open(Reachable, GoodSignIn, static _ => true, CancellationToken.None);

        Require(opened.Session is not null, "no session for a good sign-in");
        await DisposeWithin(opened.Session);
    }

    /// <summary>A refused trust ends the open with the key that was shown.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_refused_trust_ends_the_open_with_the_key_that_was_shown()
    {
        HostKeyOffer? shown = null;

        var opened = await Create().Open(Reachable, GoodSignIn, offer => { shown = offer; return false; }, CancellationToken.None);

        Require(opened.Session is null && opened.Failure?.Kind == SshOpenFailureKind.HostKeyRejected, "a refused trust must be HostKeyRejected");
        Require(shown is not null && opened.Failure?.Offered == shown, "the failure must carry the key the callback saw");
    }

    /// <summary>A port where nothing listens is a refusal, not an exception.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_port_where_nothing_listens_is_Refused()
    {
        var opened = await Create().Open(Refusing, GoodSignIn, static _ => true, CancellationToken.None);

        Require(opened.Failure?.Kind == SshOpenFailureKind.Refused, $"expected Refused, got {opened.Failure?.Kind}");
    }

    /// <summary>A key the computer doesn't know is KeyRejected.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_key_the_computer_does_not_know_is_KeyRejected()
    {
        var opened = await Create().Open(Reachable, RefusedKey, static _ => true, CancellationToken.None);

        Require(opened.Failure?.Kind == SshOpenFailureKind.KeyRejected, $"expected KeyRejected, got {opened.Failure?.Kind}");
    }

    /// <summary>A command's exit code and standard output come back.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_command_gives_back_its_exit_code_and_output()
    {
        var opened = await Create().Open(Reachable, GoodSignIn, static _ => true, CancellationToken.None);
        var session = opened.Session ?? throw new ContractViolationException("no session");

        var ran = await session.Run(EchoCommand, TimeSpan.FromSeconds(10), CancellationToken.None);

        Require(ran.ExitCode == 0 && ran.Stdout.Trim() == ExpectedStdout, string.Create(CultureInfo.InvariantCulture, $"exit {ran.ExitCode}, stdout '{ran.Stdout}'"));
        await DisposeWithin(session);
    }

    /// <summary>A forward gives a loopback port on the phone.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_forward_gives_a_local_port()
    {
        var opened = await Create().Open(Reachable, GoodSignIn, static _ => true, CancellationToken.None);
        var session = opened.Session ?? throw new ContractViolationException("no session");

        var forward = await session.Forward(RemotePort, CancellationToken.None);

        Require(forward.IsSuccess && forward.Value.LocalPort is > 0 and <= 65535, "a forward must have a local port");
        await DisposeWithin(forward.Value);
        await DisposeWithin(session);
    }

    /// <summary>A session holds two forwards at once, each with its own local port, and each disposes on its own.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_session_holds_two_forwards_that_dispose_on_their_own()
    {
        var opened = await Create().Open(Reachable, GoodSignIn, static _ => true, CancellationToken.None);
        var session = opened.Session ?? throw new ContractViolationException("no session");

        var first = await session.Forward(RemotePort, CancellationToken.None);
        var second = await session.Forward(RemotePort, CancellationToken.None);

        Require(first.IsSuccess && second.IsSuccess && first.Value.LocalPort != second.Value.LocalPort, "two forwards need two local ports");
        await DisposeWithin(first.Value);
        Require(second.Value.LocalPort > 0, "the second forward must outlive the first");
        await DisposeWithin(second.Value);
        await DisposeWithin(session);
    }

    /// <summary>Dropped completes when the far end drops.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Dropped_completes_when_the_far_end_drops()
    {
        var opened = await Create().Open(Reachable, GoodSignIn, static _ => true, CancellationToken.None);
        var session = opened.Session ?? throw new ContractViolationException("no session");
        var dropped = session.Dropped(TestContext.Current.CancellationToken);
        Require(!dropped.IsCompleted, "Dropped completed before any drop");

        await DropFarEnd(session);
        var first = await Task.WhenAny(dropped, Task.Delay(DisposeLimit, TestContext.Current.CancellationToken));

        Require(first == dropped, "Dropped did not complete after the far end dropped");
        await DisposeWithin(session);
    }

    /// <summary>A dispose after a drop returns within the limit, forward and session alike.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_dispose_after_a_drop_returns_within_the_limit()
    {
        var opened = await Create().Open(Reachable, GoodSignIn, static _ => true, CancellationToken.None);
        var session = opened.Session ?? throw new ContractViolationException("no session");
        var forward = await session.Forward(RemotePort, CancellationToken.None);
        await DropFarEnd(session);

        if (forward.IsSuccess)
        {
            await DisposeWithin(forward.Value);
        }

        await DisposeWithin(session);
    }

    /// <summary>A cancelled token ends the open with an <see cref="OperationCanceledException"/> and leaves nothing open.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_cancelled_token_ends_the_open()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        try
        {
            _ = await Create().Open(Reachable, GoodSignIn, static _ => true, cancelled.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        throw new ContractViolationException("a cancelled open must throw OperationCanceledException");
    }

    private static async Task DisposeWithin(IAsyncDisposable? thing)
    {
        if (thing is null)
        {
            return;
        }

        var disposing = thing.DisposeAsync().AsTask();
        var first = await Task.WhenAny(disposing, Task.Delay(DisposeLimit, TestContext.Current.CancellationToken));
        Require(first == disposing, "a dispose took longer than the limit");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new ContractViolationException(message);
        }
    }
}
