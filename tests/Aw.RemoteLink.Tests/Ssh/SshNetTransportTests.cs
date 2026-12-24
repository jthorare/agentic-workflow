using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.Ssh;
using Renci.SshNet;
using Renci.SshNet.Messages.Transport;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>What the SSH.NET adapter does beyond the contract, against a scratch ssh server.</summary>
[Collection(RealSsh.Name), Lane(TestLane.Heavy)]
public sealed class SshNetTransportTests : IDisposable
{
    private static readonly TimeSpan _soon = TimeSpan.FromSeconds(5);
    private readonly EnclaveKey _key = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _key.Dispose();

    [Theory]
    [InlineData("curve25519-sha256")]
    [InlineData("sntrup761x25519-sha512@openssh.com")]
    [InlineData("ecdh-sha2-nistp256")]
    public async Task It_connects_with_each_key_exchange(string algorithm)
    {
        using var server = await ScratchSshd.Start(_key, "KexAlgorithms " + algorithm);

        await using var session = await Open(server);

        Assert.Equal(0, (await session.Run("true", _soon, Ct)).ExitCode);
    }

    [Fact]
    public async Task Twenty_megabytes_go_through_a_forward_while_the_keys_change_and_the_host_key_is_asked_about_once()
    {
        using var server = await ScratchSshd.Start(_key, "RekeyLimit 1M");
        var sent = RandomNumberGenerator.GetBytes(20 * 1024 * 1024);
#pragma warning disable CA2025 // why: the test stops the listener and awaits the serving task before the listener is disposed
        using var far = new TcpListener(IPAddress.Loopback, 0);
        far.Start();
        var serving = Serve(far, sent);
#pragma warning restore CA2025
        var asked = 0;
        var opened = await new SshNetTransport(TimeProvider.System).Open(At(server), SshSignIn.WithKey(_key), _ => ++asked == 1, Ct);
        await using var session = opened.Session!;
        var forward = (await session.Forward(((IPEndPoint)far.LocalEndpoint).Port, Ct)).Value;

        var got = await Download(forward.LocalPort, sent.Length);

        Assert.Equal(SHA256.HashData(sent), SHA256.HashData(got));
        Assert.Equal(1, asked);
        Assert.False(session.Dropped(Ct).IsCompleted);
        far.Stop();
        await serving;
    }

    [Fact]
    public async Task A_server_that_allows_no_forwards_is_ForwardRefused()
    {
        using var server = await ScratchSshd.Start(_key, "AllowTcpForwarding no");
        await using var session = await Open(server);

        var forward = await session.Forward(ScratchSshd.FreePort(), Ct);

        Assert.True(forward.IsError, server.Log);
        Assert.Equal(RemoteLinkErrors.ForwardRefused.Code, forward.Error.Code);
    }

    // With nothing on Sindri's port yet this server looks like one that forbids every forward, so the answer has to name both causes.
    [Fact]
    public async Task A_server_that_allows_only_sindris_port_forwards_it_and_its_refusal_names_a_port_that_is_not_open_yet()
    {
        using var far = new TcpListener(IPAddress.Loopback, 0);
        far.Start();
        var port = ((IPEndPoint)far.LocalEndpoint).Port;
        using var server = await ScratchSshd.Start(_key, "PermitOpen 127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture));
        await using var session = await Open(server);

        var open = await session.Forward(port, Ct);
        far.Stop();
        var closed = await session.Forward(port, Ct);

        Assert.True(open.IsSuccess, server.Log);
        Assert.Equal(RemoteLinkErrors.ForwardRefused.Code, closed.Error.Code);
        Assert.Contains("nothing listens on Sindri's port yet", closed.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(70000)]
    public async Task A_port_that_does_not_exist_is_an_error_and_not_a_throw(int port)
    {
        using var server = await ScratchSshd.Start(_key);
        await using var session = await Open(server);

        Assert.Equal(RemoteLinkErrors.ForwardFailed.Code, (await session.Forward(port, Ct)).Error.Code);
    }

    [Fact]
    public async Task A_port_where_nothing_listens_yet_is_no_refusal()
    {
        using var server = await ScratchSshd.Start(_key);
        await using var session = await Open(server);

        Assert.True((await session.Forward(ScratchSshd.FreePort(), Ct)).IsSuccess);
    }

    [Fact]
    public async Task A_command_over_its_limit_ends_timed_out_and_the_session_goes_on()
    {
        using var server = await ScratchSshd.Start(_key);
        await using var session = await Open(server);

        var late = await session.Run("sleep 30", TimeSpan.FromMilliseconds(500), Ct);

        Assert.True(late.TimedOut);
        Assert.Equal("on", (await session.Run("printf on", _soon, Ct)).Stdout);
    }

    [Fact]
    public async Task A_drop_ends_a_command_that_runs()
    {
        using var server = await ScratchSshd.Start(_key);
        await using var session = await Open(server);
        var running = session.Run("sleep 30", TimeSpan.FromSeconds(30), Ct).AsTask();
        await Task.Delay(300, Ct);

        server.Cut();

        Assert.True((await running.WaitAsync(_soon, Ct)).TimedOut);
    }

    [Fact]
    public async Task A_server_that_closes_the_connection_is_a_drop()
    {
        using var server = await ScratchSshd.Start(_key, "UnusedConnectionTimeout 1");
        await using var session = await Open(server);

        _ = await session.Dropped(Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
    }

    // No sshd option makes the server send this message by itself, so the test hands it to the library the way its message loop does.
    [Fact]
    public async Task A_goodbye_message_from_the_server_is_a_drop_within_seconds()
    {
        using var server = await ScratchSshd.Start(_key);
#pragma warning disable CA2000 // why: the session owns the client and the methods and closes them
        var methods = new SignInMethods(Environment.UserName, SshSignIn.WithKey(_key));
        var client = new SshClient(new ConnectionInfo("127.0.0.1", server.Port, Environment.UserName, methods.All));
#pragma warning restore CA2000
        await using var session = new SshNetSession(client, methods, TimeProvider.System);
        await client.ConnectAsync(Ct);
        session.Watch();
        const BindingFlags Inner = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var inner = typeof(BaseClient).GetProperty("Session", Inner)!.GetValue(client)!;
        var received = inner.GetType().GetMethod("OnDisconnectReceived", Inner, [typeof(DisconnectMessage)])!;

        _ = received.Invoke(inner, [new DisconnectMessage(DisconnectReason.ByApplication, "bye")]);

        _ = await session.Dropped(Ct).WaitAsync(_soon, Ct);
        Assert.True((await session.Run("true", _soon, Ct)).TimedOut);
    }

    [Fact]
    public async Task A_computer_that_went_silent_holds_up_no_command_and_no_dispose()
    {
        using var server = await ScratchSshd.Start(_key);
        var session = await Open(server);
        var forward = (await session.Forward(ScratchSshd.FreePort(), Ct)).Value;
        server.Freeze();
        var began = Stopwatch.GetTimestamp();

        Assert.True((await session.Run("true", TimeSpan.FromSeconds(1), Ct)).TimedOut);
        await forward.DisposeAsync();
        await session.DisposeAsync();

        Assert.InRange(Stopwatch.GetElapsedTime(began), TimeSpan.Zero, TimeSpan.FromSeconds(6));
    }

    [Fact]
    public async Task A_cancel_ends_an_open_to_a_server_that_says_nothing()
    {
        using var mute = new TcpListener(IPAddress.Loopback, 0);
        mute.Start();
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var opening = new SshNetTransport(TimeProvider.System)
            .Open(new SshEndpoint("127.0.0.1", ((IPEndPoint)mute.LocalEndpoint).Port, "joi"), SshSignIn.WithKey(_key), static _ => true, cancel.Token).AsTask();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening.WaitAsync(_soon, Ct));
    }

    [Fact]
    public async Task A_password_on_a_server_that_takes_none_is_PasswordsNotAllowed()
    {
        using var server = await ScratchSshd.Start(_key);

        var opened = await new SshNetTransport(TimeProvider.System).Open(At(server), SshSignIn.WithPassword(new LinkPassword("scratch-not-real")), static _ => true, Ct);

        Assert.Equal(SshOpenFailureKind.PasswordsNotAllowed, opened.Failure?.Kind);
    }

    [Fact]
    public async Task Ten_drops_leave_no_thread_and_no_socket_behind()
    {
        using var server = await ScratchSshd.Start(_key);
        await DropOnce(server);
        var (threads, sockets) = await Settled();

        for (var i = 0; i < 10; i++)
        {
            await DropOnce(server);
        }

        var (threadsAfter, socketsAfter) = await Settled();
        Assert.InRange(threadsAfter, 0, threads + 3);
        Assert.InRange(socketsAfter, 0, sockets + 1);
    }

    private static SshEndpoint At(ScratchSshd server) => new("127.0.0.1", server.Port, Environment.UserName);

    // The lowest count over a few seconds: pool threads and half-closed sockets go away by themselves.
    private static async Task<(int Threads, int Sockets)> Settled()
    {
        var (threads, sockets) = (int.MaxValue, int.MaxValue);
        for (var i = 0; i < 40; i++)
        {
            await Task.Delay(100, Ct);
            threads = Math.Min(threads, Directory.GetDirectories("/proc/self/task").Count(Named));
            sockets = Math.Min(sockets, new DirectoryInfo("/proc/self/fd").GetFileSystemInfos().Count(static f => f.LinkTarget?.StartsWith("socket:", StringComparison.Ordinal) == true));
        }

        return (threads, sockets);
    }

    // Every thread but those of the thread pool, which grows with the load of the box.
    private static bool Named(string task)
    {
        try
        {
            return !File.ReadAllText(Path.Combine(task, "comm")).StartsWith(".NET TP", StringComparison.Ordinal);
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static async Task Serve(TcpListener far, byte[] bytes)
    {
        try
        {
            while (true)
            {
                using var one = await far.AcceptTcpClientAsync(Ct);
                var ask = new byte[1];
                if (await one.GetStream().ReadAsync(ask, Ct) > 0)
                {
                    await one.GetStream().WriteAsync(bytes, Ct);
                }
            }
        }
        catch (SocketException)
        {
            // The test stopped the listener.
        }
        catch (InvalidOperationException) when (!far.Server.IsBound)
        {
            // The test stopped the listener between two accepts: "Not listening".
        }
    }

    private static async Task<byte[]> Download(int port, int length)
    {
        using var near = new TcpClient(AddressFamily.InterNetwork);
        await near.ConnectAsync(IPAddress.Loopback, port, Ct);
        await near.GetStream().WriteAsync(new byte[1], Ct);
        var got = new byte[length];
        await near.GetStream().ReadExactlyAsync(got, Ct);
        return got;
    }

    private async Task DropOnce(ScratchSshd server)
    {
        var session = await Open(server);
        var forward = (await session.Forward(ScratchSshd.FreePort(), Ct)).Value;
        var dropped = session.Dropped(Ct);
        server.Cut();
        _ = await dropped.WaitAsync(_soon, Ct);
        await forward.DisposeAsync();
        await session.DisposeAsync();
    }

    private async Task<ISshSession> Open(ScratchSshd server)
    {
        var opened = await new SshNetTransport(TimeProvider.System).Open(At(server), SshSignIn.WithKey(_key), static _ => true, Ct);
        Assert.True(opened.Session is not null, $"{opened.Failure}\n{server.Log}");
        return opened.Session;
    }
}
