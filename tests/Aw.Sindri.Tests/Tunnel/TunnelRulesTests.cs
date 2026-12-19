using Aw.Sindri.Core.Tunnel;
using static Aw.Sindri.Core.SindriErrors;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>How ssh's own words become the error a person reads, and what the table shows for a host whose keeper died (tunnel design 4 to 6).</summary>
public sealed class TunnelRulesTests
{
    private static readonly SshHost _box = SshHost.Parse("box").Value;

    [Fact, Trait("Lane", "unit")]
    public void An_untrusted_host_key_tells_the_person_to_run_ssh_once_in_a_terminal()
    {
        var error = TunnelRules.SshFailure(_box, "Host key verification failed.\n");

        Assert.Equal(SshHostKey.Code, error.Code);
        Assert.Contains("run 'ssh box' once in a terminal", error.Message, StringComparison.Ordinal);
        Assert.Contains("Host key verification failed.", error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_changed_host_key_warning_is_a_host_key_failure_and_names_sshs_last_line()
    {
        const string Stderr = "@@@@@@@@\n@    WARNING: REMOTE HOST IDENTIFICATION HAS CHANGED!     @\n@@@@@@@@\nSomeone could be eavesdropping on you right now!\nHost key verification failed.\n";

        var error = TunnelRules.SshFailure(_box, Stderr);

        Assert.Equal(SshHostKey.Code, error.Code);
        Assert.Contains("Host key verification failed.", error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_refused_login_is_a_login_failure()
    {
        var error = TunnelRules.SshFailure(_box, "joi@box: Permission denied (publickey).");

        Assert.Equal(SshLogin.Code, error.Code);
        Assert.Contains("Permission denied (publickey).", error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("ssh: connect to host box port 22: Connection refused")]
    [InlineData("ssh: Could not resolve hostname nope: Name or service not known")]
    [InlineData("ssh: connect to host box port 22: Connection timed out")]
    public void A_host_that_cannot_be_reached_is_an_unreachable_failure_with_sshs_words(string stderr)
    {
        var error = TunnelRules.SshFailure(_box, stderr);

        Assert.Equal(SshUnreachable.Code, error.Code);
        Assert.Contains(stderr, error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Silence_from_ssh_is_unreachable_and_says_ssh_gave_no_reason()
    {
        var error = TunnelRules.SshFailure(_box, string.Empty);

        Assert.Equal(SshUnreachable.Code, error.Code);
        Assert.Contains("ssh gave no reason", error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_forward_that_cannot_listen_is_a_forward_conflict_that_names_the_ssh_config_fix()
    {
        var error = TunnelRules.SshFailure(_box, "bind [127.0.0.1]:50001: Address already in use");

        Assert.Equal(ForwardConflict.Code, error.Code);
        Assert.Contains("Address already in use", error.Message, StringComparison.Ordinal);
        Assert.Contains("LocalForward, RemoteForward or DynamicForward for box", error.Message, StringComparison.Ordinal);
        Assert.Contains("close that session", error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("Could not request local forwarding.")]
    [InlineData("Error: remote port forwarding failed for listen port 7411")]
    [InlineData("channel_setup_fwd_listener_tcpip: cannot listen to port: 50001")]
    public void The_other_forward_lines_of_ssh_are_forward_conflicts_too(string stderr)
    {
        Assert.Equal(ForwardConflict.Code, TunnelRules.SshFailure(_box, stderr).Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_forward_conflict_is_never_tried_again()
    {
        Assert.False(TunnelRules.Retries(ForwardConflict.With("x"), everConnected: true));
        Assert.False(TunnelRules.Retries(HostChanged.With("x"), everConnected: true));
    }

    [Fact, Trait("Lane", "unit")]
    public void Clean_drops_every_control_character_and_keeps_the_words()
    {
        var clean = TunnelRules.Clean("\u001b[31mred\u001b[0m\u0007 text\u009b");

        Assert.Equal("[31mred[0m text", clean);
        Assert.DoesNotContain(clean, static c => char.IsControl(c));
    }

    [Fact, Trait("Lane", "unit")]
    public void Clean_turns_each_whitespace_run_into_one_space()
    {
        Assert.Equal("a b c", TunnelRules.Clean("  a\t\t b\r\n\n c  "));
    }

    [Fact, Trait("Lane", "unit")]
    public void Clean_cuts_a_long_line_to_300_characters_and_an_ellipsis()
    {
        var clean = TunnelRules.Clean(new string('x', 5000));

        Assert.Equal(301, clean.Length);
        Assert.EndsWith("…", clean, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_escape_sequence_in_sshs_stderr_never_reaches_the_message()
    {
        var error = TunnelRules.SshFailure(_box, "ssh: connect to host box port 22: \u001b]0;pwned\u0007Connection refused");

        Assert.DoesNotContain(error.Message, static c => char.IsControl(c));
    }

    [Fact, Trait("Lane", "unit")]
    public void Only_the_last_line_of_sshs_stderr_goes_into_the_message()
    {
        var error = TunnelRules.SshFailure(_box, "debug noise\nssh: connect to host box port 22: Connection refused\n");

        Assert.DoesNotContain("debug noise", error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(TunnelPhase.Connected)]
    [InlineData(TunnelPhase.Connecting)]
    [InlineData(TunnelPhase.Reconnecting)]
    public void A_phase_that_needs_a_keeper_shows_disconnected_when_the_keeper_is_dead(TunnelPhase phase)
    {
        Assert.Equal(TunnelPhase.Disconnected, Entry(phase).Shown(keeperAlive: false));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(TunnelPhase.Connected)]
    [InlineData(TunnelPhase.Connecting)]
    [InlineData(TunnelPhase.Reconnecting)]
    public void A_live_keeper_shows_the_recorded_phase(TunnelPhase phase)
    {
        Assert.Equal(phase, Entry(phase).Shown(keeperAlive: true));
    }

    [Fact, Trait("Lane", "unit")]
    public void Needs_you_stays_needs_you_with_a_dead_keeper()
    {
        Assert.Equal(TunnelPhase.NeedsYou, Entry(TunnelPhase.NeedsYou).Shown(keeperAlive: false));
    }

    private static RemoteHostEntry Entry(TunnelPhase phase) => new("box", phase, default);
}
