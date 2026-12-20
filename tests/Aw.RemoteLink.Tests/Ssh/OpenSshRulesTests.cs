using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.OpenSsh;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>The command lines of the ssh program, and what its words mean.</summary>
[Lane(TestLane.Unit)]
public sealed class OpenSshRulesTests
{
    private static readonly SshEndpoint _desk = new("desk", 2222, "me");

    [Fact]
    public void The_connection_keeps_the_host_key_check_on_and_names_the_host_after_two_dashes()
    {
        var arguments = SshArguments.Master(_desk, config: null, "/tmp/a/s");

        Assert.Equal(["-o", "ControlPath=/tmp/a/s", "-p", "2222", "-l", "me", "--", "desk", "cat >/dev/null"], arguments.TakeLast(9), StringComparer.Ordinal);
        Assert.Contains("StrictHostKeyChecking=yes", arguments, StringComparer.Ordinal);
        Assert.Contains("BatchMode=yes", arguments, StringComparer.Ordinal);
        Assert.Contains("ForwardAgent=no", arguments, StringComparer.Ordinal);
        Assert.DoesNotContain(arguments, static a => a.Contains("KnownHosts", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("-F", arguments, StringComparer.Ordinal);
        Assert.Equal(["-F", "/tmp/c"], SshArguments.Master(_desk, "/tmp/c", "/tmp/a/s").Take(2), StringComparer.Ordinal);
    }

    [Fact]
    public void Every_short_call_reads_no_config_and_can_open_no_connection_of_its_own() =>
        Assert.All(
            [SshArguments.Command("/s", "x"), SshArguments.Open("/s", 1, 2), SshArguments.Cancel("/s", 1, 2), SshArguments.Exit("/s")],
            static a =>
            {
                Assert.Equal(["-F", "none"], a.Take(2), StringComparer.Ordinal);
                Assert.Contains("ProxyCommand=false", a, StringComparer.Ordinal);
                Assert.Contains("ControlMaster=no", a, StringComparer.Ordinal);
            });

    [Fact]
    public void A_forward_names_loopback_on_both_ends() => Assert.Contains("127.0.0.1:5000:127.0.0.1:7433", SshArguments.Open("/s", 5000, 7433), StringComparer.Ordinal);

    [Fact]
    public void A_percent_in_the_socket_path_is_kept_from_ssh() => Assert.Contains("ControlPath=/a%%h/s", SshArguments.Exit("/a%h/s"), StringComparer.Ordinal);

    [Theory]
    [InlineData("desk", "me", 22, true)]
    [InlineData("::1", "me", 22, true)]
    [InlineData("-oProxyCommand=x", "me", 22, false)]
    [InlineData("desk", "-oProxyCommand=x", 22, false)]
    [InlineData("you@desk", "me", 22, false)]
    [InlineData("de sk", "me", 22, false)]
    [InlineData("desk\n", "me", 22, false)]
    [InlineData("", "me", 22, false)]
    [InlineData("desk", "", 22, false)]
    [InlineData("desk", "me", 0, false)]
    public void A_host_or_a_login_that_ssh_could_read_as_an_option_is_refused(string host, string user, int port, bool takes) =>
        Assert.Equal(takes, SshArguments.Takes(new SshEndpoint(host, port, user)));

    [Fact]
    public async Task A_password_and_a_bad_host_are_refused_before_ssh_starts()
    {
        var transport = new OpenSshTransport("/nowhere", TimeProvider.System);

        var password = await transport.Open(_desk, SshSignIn.WithPassword(new LinkPassword("secret")), static _ => true, TestContext.Current.CancellationToken);
        var host = await transport.Open(_desk with { Host = "-x" }, SshSignIn.WithPassword(new LinkPassword("secret")), static _ => true, TestContext.Current.CancellationToken);

        Assert.Equal(SshOpenFailureKind.Other, password.Failure?.Kind);
        Assert.DoesNotContain("secret", password.Failure?.Text, StringComparison.Ordinal);
        Assert.Null(host.Session);
    }

    [Theory]
    [InlineData("Host key verification failed.", SshOpenFailureKind.KnownHostsRefused)]
    [InlineData("@    WARNING: REMOTE HOST IDENTIFICATION HAS CHANGED!     @", SshOpenFailureKind.KnownHostsRefused)]
    [InlineData("me@desk: Permission denied (publickey).", SshOpenFailureKind.KeyRejected)]
    [InlineData("Received disconnect from 10.0.0.1 port 22:2: Too many authentication failures", SshOpenFailureKind.KeyRejected)]
    [InlineData("ssh: Could not resolve hostname desk: Name or service not known", SshOpenFailureKind.NameNotFound)]
    [InlineData("ssh: connect to host desk port 22: Connection refused", SshOpenFailureKind.Refused)]
    [InlineData("ssh: connect to host desk port 22: Connection timed out", SshOpenFailureKind.TimedOut)]
    [InlineData("ssh: connect to host desk port 22: Operation timed out", SshOpenFailureKind.TimedOut)]
    [InlineData("ssh: connect to host desk port 22: No route to host", SshOpenFailureKind.Unreachable)]
    [InlineData("ssh: connect to host desk port 22: Network is unreachable", SshOpenFailureKind.Unreachable)]
    [InlineData("kex_exchange_identification: Connection closed by remote host", SshOpenFailureKind.Other)]
    public void Each_reason_ssh_gives_has_its_kind(string said, SshOpenFailureKind kind)
    {
        var failure = SshTalk.Failure([said], "desk", offered: null);

        Assert.Equal(kind, failure.Kind);
        Assert.Contains(LinkRules.Clean(said), failure.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("debug1: Server host key: ssh-ed25519 SHA256:rU0I5W4cAa4HVqLWj78E5pcFXv6Bwo5LJ2Pw8RKGbjA", "ssh-ed25519", 256)]
    [InlineData("debug1: Server host key: ecdsa-sha2-nistp384 SHA256:rU0I5W4cAa4HVqLWj78E5pcFXv6Bwo5LJ2Pw8RKGbjA", "ecdsa-sha2-nistp384", 384)]
    [InlineData("debug1: Server host key: ssh-rsa SHA256:rU0I5W4cAa4HVqLWj78E5pcFXv6Bwo5LJ2Pw8RKGbjA", "ssh-rsa", 0)]
    [InlineData("debug1: Server host certificate: ssh-ed25519-cert-v01@openssh.com SHA256:rU0I5W4cAa4HVqLWj78E5pcFXv6Bwo5LJ2Pw8RKGbjA, serial 0 ID \"x\"", "ssh-ed25519-cert-v01@openssh.com", 256)]
    public void The_host_key_is_read_from_the_debug_line(string line, string type, int bits) =>
        Assert.Equal(new HostKeyOffer(type, "rU0I5W4cAa4HVqLWj78E5pcFXv6Bwo5LJ2Pw8RKGbjA", bits), SshTalk.HostKey(line));

    [Theory]
    [InlineData("Server host key: ssh-ed25519 SHA256:abc")]
    [InlineData("debug1: Server host key: ssh-ed25519")]
    [InlineData("debug1: Remote: Server host key: x SHA256:abc")]
    public void Nothing_else_passes_for_a_host_key(string line) => Assert.Null(SshTalk.HostKey(line));

    [Theory, Trait("Lane", "unit")]
    [InlineData("debug1: Exit status -1", true)]
    [InlineData("Transferred: sent 3560, received 3376 bytes, in 3.0 seconds", true)]
    [InlineData("Bytes per second: sent 1203.5, received 1141.3", true)]
    [InlineData("Connection to 127.0.0.1 closed by remote host.", false)]
    public void The_reason_a_connection_ended_is_never_a_debug_line_or_the_traffic_count(string line, bool noise) => Assert.Equal(noise, SshTalk.IsNoise(line));
}
