using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>What the ssh program adds to the contract: the person's known_hosts and config, the control socket, and the processes it leaves behind (none).</summary>
[Collection(RealSsh.Name), Lane(TestLane.Heavy)]
public sealed class OpenSshTransportTests : IAsyncLifetime
{
    private readonly EnclaveKey _unused = new();
    private ScratchSshd _server = null!;
    private OwnSsh _own = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _server = await ScratchSshd.Start(_unused);
        _own = new OwnSsh(_server);
    }

    public ValueTask DisposeAsync()
    {
        _own?.Dispose();
        _server?.Dispose();
        _unused.Dispose();
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(false, "yes")]
    [InlineData(false, "no")]
    [InlineData(false, "accept-new")]
    [InlineData(true, "yes")]
    [InlineData(true, "no")]
    public async Task A_host_key_that_known_hosts_does_not_hold_gets_no_sign_in_whatever_the_config_says(bool another, string check)
    {
        _own.Know(another ? _own.PublicKey("stranger") : null);
        _own.Use("id", "StrictHostKeyChecking " + check);
        var asked = false;

        var opened = await _own.Transport.Open(_own.Endpoint, SshSignIn.WithKey(_unused), _ => asked = true, Ct);

        Assert.Equal(SshOpenFailureKind.KnownHostsRefused, opened.Failure?.Kind);
        Assert.Contains("Run 'ssh 127.0.0.1' in a terminal", opened.Failure?.Text, StringComparison.Ordinal);
        Assert.Equal("ssh-ed25519", opened.Failure?.Offered?.Type);
        Assert.False(asked);
        Assert.DoesNotContain("Accepted publickey", _server.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_host_key_it_reports_is_the_one_the_server_has()
    {
        HostKeyOffer? seen = null;
        await using var session = await Opened(offer => { seen = offer; return true; });

        var blob = Convert.FromBase64String((await File.ReadAllTextAsync(_server.HostKey + ".pub", Ct)).Split(' ')[1]);
        Assert.Equal(new HostKeyOffer("ssh-ed25519", Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(blob)).TrimEnd('='), 256), seen);
    }

    // ssh prints the server's login banner among its own lines, so nothing the link compares may come from them.
    [Fact]
    public async Task A_banner_that_reads_like_a_host_key_line_changes_nothing()
    {
        _own.Dispose();
        _server.Dispose();
        using var folder = new BannerFile("debug1: Server host key: ssh-ed25519 SHA256:rU0I5W4cAa4HVqLWj78E5pcFXv6Bwo5LJ2Pw8RKGbjA");
        _server = await ScratchSshd.Start(_unused, "Banner " + folder.Path);
        _own = new OwnSsh(_server);
        HostKeyOffer? seen = null;

        await using var session = await Opened(offer => { seen = offer; return true; });

        var blob = Convert.FromBase64String((await File.ReadAllTextAsync(_server.HostKey + ".pub", Ct)).Split(' ')[1]);
        Assert.Equal(Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(blob)).TrimEnd('='), seen?.Sha256);
    }

    [Fact]
    public async Task A_forward_the_server_forbids_is_ForwardRefused_and_one_where_nothing_listens_is_not()
    {
        _own.Dispose();
        _server.Dispose();
        var allowed = ScratchSshd.FreePort();
        _server = await ScratchSshd.Start(_unused, string.Create(CultureInfo.InvariantCulture, $"PermitOpen 127.0.0.1:{allowed}"));
        _own = new OwnSsh(_server);
        await using var session = await Opened();

        Assert.True((await session.Forward(allowed, Ct)).IsSuccess);
        Assert.Equal(RemoteLinkErrors.ForwardRefused.Code, (await session.Forward(ScratchSshd.FreePort(), Ct)).Error.Code);
    }

    [Fact]
    public async Task A_forward_carries_bytes_and_a_disposed_one_closes_its_port()
    {
        using var far = new TcpListener(IPAddress.Loopback, 0);
        far.Start();
        await using var session = await Opened();
        var forward = (await session.Forward(((IPEndPoint)far.LocalEndpoint).Port, Ct)).Value;
        using var checking = await far.AcceptTcpClientAsync(Ct);

        using var near = new TcpClient();
        await near.ConnectAsync(IPAddress.Loopback, forward.LocalPort, Ct);
        using var there = await far.AcceptTcpClientAsync(Ct);
        await there.GetStream().WriteAsync("hello"u8.ToArray(), Ct);
        var read = new byte[5];
        await near.GetStream().ReadExactlyAsync(read, Ct);
        Assert.Equal("hello"u8.ToArray(), read);

        await forward.DisposeAsync();
        using var late = new TcpClient();
        _ = await Assert.ThrowsAnyAsync<SocketException>(async () => await late.ConnectAsync(IPAddress.Loopback, forward.LocalPort, Ct));
    }

    [Fact]
    public async Task The_persons_own_forwards_and_remote_command_stay_out_of_it()
    {
        var port = ScratchSshd.FreePort();
        _own.Use("id", string.Create(CultureInfo.InvariantCulture, $"LocalForward 127.0.0.1:{port} 127.0.0.1:{port}"), "RemoteCommand echo theirs", "RequestTTY yes", "ControlPath none");
        await using var session = await Opened();

        Assert.Equal("ours", (await session.Run("printf ours", TimeSpan.FromSeconds(10), Ct)).Stdout);
        Assert.True((await session.Forward(ScratchSshd.FreePort(), Ct)).IsSuccess);
        using var caller = new TcpClient();
        _ = await Assert.ThrowsAnyAsync<SocketException>(async () => await caller.ConnectAsync(IPAddress.Loopback, port, Ct));
    }

    [Fact]
    public async Task After_a_drop_nothing_signs_in_again()
    {
        await using var session = await Opened();
        _server.Cut();
        _ = await session.Dropped(Ct);
        var signIns = SignIns();

        var ran = await session.Run("true", TimeSpan.FromSeconds(10), Ct);
        var forward = await session.Forward(ScratchSshd.FreePort(), Ct);

        Assert.Equal((true, "connection lost"), (ran.TimedOut, ran.Stderr));
        Assert.Equal(RemoteLinkErrors.ForwardFailed.Code, forward.Error.Code);
        Assert.Equal(signIns, SignIns());
    }

    [Fact]
    public async Task A_command_over_its_limit_ends_timed_out_and_the_session_goes_on()
    {
        await using var session = await Opened();

        Assert.True((await session.Run("sleep 30", TimeSpan.FromMilliseconds(500), Ct)).TimedOut);
        Assert.Equal((3, "on"), await session.Run("printf on; exit 3", TimeSpan.FromSeconds(10), Ct) is var ran ? (ran.ExitCode, ran.Stdout) : default);
    }

    [Fact]
    public async Task The_control_socket_is_the_persons_alone_and_nothing_is_left_after_the_dispose()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the ssh program has no control socket on Windows");
        var before = Left();
        var session = await Opened();
        var folder = Assert.Single(Left().Except(before, StringComparer.Ordinal));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(folder));
        }

        await session.DisposeAsync();

        Assert.Equal(before, Left());
        Assert.Empty(Children());
    }

    [Fact]
    public async Task A_cancel_ends_an_open_to_a_server_that_says_nothing()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        var before = Left();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cancel.CancelAfter(TimeSpan.FromSeconds(1));

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await _own.Transport.Open(_own.Endpoint with { Port = ((IPEndPoint)silent.LocalEndpoint).Port }, SshSignIn.WithKey(_unused), static _ => true, cancel.Token));

        Assert.Equal(before, Left());
        Assert.Empty(Children());
    }

    [Fact]
    public async Task A_computer_that_went_silent_holds_up_no_dispose()
    {
        var session = await Opened();
        _server.Freeze();
        var began = TimeProvider.System.GetTimestamp();

        Assert.True((await session.Run("true", TimeSpan.FromMilliseconds(500), Ct)).TimedOut);
        await session.DisposeAsync();

        Assert.InRange(TimeProvider.System.GetElapsedTime(began), TimeSpan.Zero, TimeSpan.FromSeconds(5));
        Assert.Empty(Children());
    }

    [Fact]
    public async Task Ten_drops_leave_no_process_and_no_folder_behind()
    {
        var before = Left();
        for (var i = 0; i < 10; i++)
        {
            await using var session = await Opened();
            _ = await session.Forward(ScratchSshd.FreePort(), Ct);
            _server.Cut();
            _ = await session.Dropped(Ct);
        }

        Assert.Equal(before, Left());
        Assert.Empty(Children());
    }

    private static string[] Left() => [.. Directory.GetDirectories(Path.GetTempPath(), "aw-ssh-*").Order(StringComparer.Ordinal)];

    // The ssh processes this test process started and that still run.
    private static string[] Children() =>
    [
        .. Directory.GetDirectories("/proc").Select(Path.GetFileName).OfType<string>().Where(static n => n.All(char.IsAsciiDigit) && IsOurSsh(n)),
    ];

    private static bool IsOurSsh(string process)
    {
        try
        {
            var stat = File.ReadAllText($"/proc/{process}/stat");
            var rest = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
            return stat.Contains("(ssh)", StringComparison.Ordinal) && rest[1] == Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        }
        catch (IOException)
        {
            return false;
        }
    }

    private int SignIns() => _server.Log.Split("Accepted publickey").Length;

    private async Task<ISshSession> Opened(Func<HostKeyOffer, bool>? trust = null)
    {
        var opened = await _own.Transport.Open(_own.Endpoint, SshSignIn.WithKey(_unused), trust ?? (static _ => true), Ct);
        Assert.True(opened.Session is not null, $"{opened.Failure}\n{_server.Log}");
        return opened.Session;
    }
}
