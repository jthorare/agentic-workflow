using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>The ssh argument lists: one forward bound to loopback, no host-key override, and the host after '--' so it never reads as an option.</summary>
public sealed class SshArgvTests
{
    private static readonly SshHost _box = SshHost.Parse("box").Value;

    [Fact, Trait("Lane", "unit")]
    public void Tunnel_forwards_one_loopback_port_to_the_hosts_loopback_port()
    {
        var argv = SshArgv.Tunnel(_box, config: null, new TunnelPorts(50001, 7411));

        var at = argv.ToList().IndexOf("-L");
        Assert.True(at >= 0);
        Assert.Equal("127.0.0.1:50001:127.0.0.1:7411", argv[at + 1]);
        Assert.Equal(1, argv.Count(static a => a == "-L"));
        Assert.Contains("-N", argv);
        Assert.Contains("-n", argv);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("BatchMode=yes")]
    [InlineData("ConnectTimeout=10")]
    [InlineData("ServerAliveInterval=15")]
    [InlineData("ServerAliveCountMax=3")]
    [InlineData("RemoteCommand=none")]
    [InlineData("RequestTTY=no")]
    [InlineData("ControlMaster=no")]
    [InlineData("ControlPath=none")]
    public void Tunnel_sets_each_safety_option_as_an_o_pair(string option)
    {
        var argv = SshArgv.Tunnel(_box, config: null, new TunnelPorts(50001, 7411));

        var at = argv.ToList().IndexOf(option);
        Assert.True(at > 0);
        Assert.Equal("-o", argv[at - 1]);
    }

    [Fact, Trait("Lane", "unit")]
    public void Tunnel_ends_with_the_option_stop_then_the_host()
    {
        var argv = SshArgv.Tunnel(_box, config: null, new TunnelPorts(50001, 7411));

        Assert.Equal(["--", "box"], argv.TakeLast(2));
    }

    [Fact, Trait("Lane", "unit")]
    public void No_argv_touches_the_host_key_check_so_ssh_keeps_doing_it()
    {
        var all = SshArgv.Tunnel(_box, "/tmp/cfg", new TunnelPorts(50001, 7411))
            .Concat(SshArgv.Command(_box, "/tmp/cfg", SshArgv.StatusCommand))
            .Concat(SshArgv.Resolve(_box, "/tmp/cfg"));

        foreach (var word in all)
        {
            Assert.DoesNotContain("StrictHostKeyChecking", word, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("UserKnownHostsFile", word, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("CheckHostIP", word, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void A_config_path_comes_first_as_F_and_no_config_adds_no_F()
    {
        var with = SshArgv.Tunnel(_box, "/tmp/cfg", new TunnelPorts(50001, 7411));
        var without = SshArgv.Tunnel(_box, config: null, new TunnelPorts(50001, 7411));

        Assert.Equal(["-F", "/tmp/cfg"], with.Take(2));
        Assert.DoesNotContain("-F", without);
    }

    [Fact, Trait("Lane", "unit")]
    public void Command_ends_with_the_option_stop_the_host_and_the_command_as_one_element()
    {
        var argv = SshArgv.Command(_box, config: null, SshArgv.StatusCommand);

        Assert.Equal(["--", "box", SshArgv.StatusCommand], argv.TakeLast(3));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_status_and_pair_commands_run_sindri_remote_with_json_output()
    {
        Assert.EndsWith("sindri remote status --json", SshArgv.StatusCommand, StringComparison.Ordinal);
        Assert.EndsWith("sindri remote pair --json", SshArgv.PairCommand, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Resolve_asks_ssh_for_its_config_dump_of_the_host()
    {
        var argv = SshArgv.Resolve(_box, config: null);

        Assert.Equal(["-G", "--", "box"], argv.TakeLast(3));
        Assert.Contains("RemoteCommand=none", argv);
        Assert.Contains("ClearAllForwardings=yes", argv);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("PermitLocalCommand=no")]
    [InlineData("ForwardAgent=no")]
    [InlineData("ForwardX11=no")]
    public void Every_argv_turns_off_local_commands_agent_and_x11_forwarding(string option)
    {
        foreach (var argv in new[] { SshArgv.Tunnel(_box, config: null, new TunnelPorts(50001, 7411)), SshArgv.Command(_box, config: null, SshArgv.StatusCommand), SshArgv.Resolve(_box, config: null) })
        {
            var at = argv.ToList().IndexOf(option);
            Assert.True(at > 0);
            Assert.Equal("-o", argv[at - 1]);
        }
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("RemoteCommand=none")]
    [InlineData("ClearAllForwardings=yes")]
    public void The_short_runs_ignore_the_persons_own_remote_command_and_forwards(string option)
    {
        foreach (var argv in new[] { SshArgv.Command(_box, config: null, SshArgv.StatusCommand), SshArgv.Command(_box, config: null, SshArgv.PairCommand), SshArgv.Resolve(_box, config: null) })
        {
            var at = argv.ToList().IndexOf(option);
            Assert.True(at > 0);
            Assert.Equal("-o", argv[at - 1]);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void The_tunnel_never_clears_forwardings_because_that_would_clear_its_own_L()
    {
        var argv = SshArgv.Tunnel(_box, config: null, new TunnelPorts(50001, 7411));

        Assert.DoesNotContain(argv, static a => a.StartsWith("ClearAllForwardings", StringComparison.Ordinal));
        Assert.Contains("-L", argv);
    }

    [Fact, Trait("Lane", "unit")]
    public void No_argv_ends_ssh_on_a_failed_forward_because_the_persons_own_config_forwards_may_fail()
    {
        var all = SshArgv.Tunnel(_box, config: null, new TunnelPorts(50001, 7411)).Concat(SshArgv.Command(_box, config: null, SshArgv.StatusCommand)).Concat(SshArgv.Resolve(_box, config: null));

        Assert.DoesNotContain(all, static a => a.StartsWith("ExitOnForwardFailure", StringComparison.Ordinal));
    }
}
