using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Tests.Rules;

public sealed class LinkRulesTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(4, 8)]
    [InlineData(5, 15)]
    [InlineData(6, 15)]
    [InlineData(40, 15)]
    public void The_backoff_is_1_2_4_8_then_15_seconds(int attempt, int seconds) => Assert.Equal(TimeSpan.FromSeconds(seconds), LinkRules.Backoff(attempt));

    [Theory, Trait("Lane", "unit")]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(4, 8)]
    [InlineData(5, 16)]
    [InlineData(6, 30)]
    [InlineData(4000, 30)]
    public void A_link_that_keeps_trying_waits_1_2_4_8_16_then_30_seconds(int attempt, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), LinkRules.KeptPause(attempt));

    [Theory, Trait("Lane", "unit")]
    [InlineData(LinkFailure.Unreachable, true)]
    [InlineData(LinkFailure.ConnectionRefused, true)]
    [InlineData(LinkFailure.Other, true)]
    [InlineData(LinkFailure.PortClosed, true)]
    [InlineData(LinkFailure.HostKeyChanged, false)]
    [InlineData(LinkFailure.KeyRejected, false)]
    [InlineData(LinkFailure.AccessEnded, false)]
    [InlineData(LinkFailure.ComputerChanged, false)]
    [InlineData(LinkFailure.RemoteOff, false)]
    [InlineData(LinkFailure.KnownHostsRefused, false)]
    public void A_reconnect_retries_only_what_waiting_can_fix(LinkFailure failure, bool retries) => Assert.Equal(retries, LinkRules.Retries(failure, attempt: 1));

    [Theory, Trait("Lane", "unit")]
    [InlineData(1, true)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void A_sindri_that_is_not_running_and_a_refused_forward_get_the_tries_a_restart_needs(int attempt, bool retries)
    {
        Assert.Equal(retries, LinkRules.Retries(LinkFailure.SindriNotRunning, attempt));
        Assert.Equal(retries, LinkRules.Retries(LinkFailure.ForwardingRefused, attempt));
    }

    [Fact, Trait("Lane", "unit")]
    public void Clean_drops_control_characters_and_escape_sequences_and_folds_whitespace() =>
        Assert.Equal("a[31mb c d", LinkRules.Clean("a\u001b[31mb\u0007\n\n c\t\td\u0085"));

    [Fact, Trait("Lane", "unit")]
    public void Clean_cuts_to_300_characters_with_an_ellipsis()
    {
        var clean = LinkRules.Clean(new string('x', 1000));

        Assert.Equal(301, clean.Length);
        Assert.EndsWith("…", clean, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Clean_leaves_short_plain_text_alone() => Assert.Equal("connection refused", LinkRules.Clean("connection refused"));

    [Fact, Trait("Lane", "unit")]
    public void Clean_of_nothing_is_nothing() => Assert.Equal(string.Empty, LinkRules.Clean(string.Empty));

    [Fact, Trait("Lane", "unit")]
    public void The_last_line_of_a_remote_error_is_the_one_to_show() =>
        Assert.Equal("the real error", LinkRules.LastLine("noise\nmore noise\nthe real error\n"));

    [Theory, Trait("Lane", "unit")]
    [InlineData(127, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public void Exit_127_means_the_sindri_command_is_missing(int exit, bool missing) =>
        Assert.Equal(missing, LinkRules.NoSindri(new SshRun(exit, string.Empty, string.Empty)));

    [Fact, Trait("Lane", "unit")]
    public void The_unreadable_message_names_the_command_and_cleans_what_came_back()
    {
        var text = LinkRules.Unreadable("remote status", new SshRun(3, "garbage\u001b[2J", "oops"));

        Assert.Contains("remote status", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', text);
        Assert.DoesNotContain("garbage", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_start_command_has_a_linux_form_and_a_mac_form_picked_by_uname()
    {
        Assert.Contains("uname -s", SindriCommands.Start, StringComparison.Ordinal);
        Assert.Contains("launchctl", SindriCommands.Start, StringComparison.Ordinal);
        Assert.Contains("nohup", SindriCommands.Start, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_sindri_command_looks_for_sindri_in_the_three_places_in_order()
    {
        Assert.All([SindriCommands.Status, SindriCommands.Pair, SindriCommands.Start], static command =>
        {
            var path = command.IndexOf("for c in sindri ", StringComparison.Ordinal);
            var local = command.IndexOf("$HOME/.local/bin/sindri", StringComparison.Ordinal);
            var toolkit = command.IndexOf("$HOME/.agentic-workflow/bin/cs/current/sindri", StringComparison.Ordinal);
            Assert.True(path >= 0 && path < local && local < toolkit, command);
            Assert.Contains("exit 127", command, StringComparison.Ordinal);
        });
    }

    [Fact, Trait("Lane", "unit")]
    public void The_linux_start_uses_setsid_when_there_is_one_and_nohup_either_way()
    {
        Assert.Contains("command -v setsid", SindriCommands.Start, StringComparison.Ordinal);
        Assert.Contains("setsid nohup", SindriCommands.Start, StringComparison.Ordinal);
        Assert.Contains("</dev/null", SindriCommands.Start, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_remove_script_renames_a_temp_file_beside_the_real_target_and_never_copies_over_it()
    {
        var script = AuthorizedKeysCommands.RemoveScript;

        Assert.Contains("readlink -f", script, StringComparison.Ordinal);
        Assert.Contains("mktemp \"$r.sindri-phone.", script, StringComparison.Ordinal);
        Assert.Contains("mv -f \"$t\" \"$r\"", script, StringComparison.Ordinal);
        Assert.DoesNotContain("cat \"$t\" >", script, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_install_script_appends_and_never_rewrites_the_file()
    {
        var script = AuthorizedKeysCommands.InstallScript;

        Assert.Contains(">> \"$f\"", script, StringComparison.Ordinal);
        Assert.DoesNotContain("mv ", script, StringComparison.Ordinal);
        Assert.DoesNotContain("> \"$t\"", script, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_sindri_command_puts_the_local_bin_directory_on_the_path_and_never_asks_a_question()
    {
        Assert.All([SindriCommands.Status, SindriCommands.Pair, SindriCommands.Start], static command =>
        {
            Assert.Contains(".local/bin", command, StringComparison.Ordinal);
            Assert.DoesNotContain("sudo", command, StringComparison.Ordinal);
        });
    }

    [Fact, Trait("Lane", "unit")]
    public void The_key_line_the_phone_writes_ends_with_its_marker_and_has_three_fields()
    {
        var signer = new Testing.FakeKeySigner("seed");

        var line = AuthorizedKeyLine.Render(signer, "laptop").Value;

        Assert.Equal(3, line.Split(' ').Length);
        Assert.EndsWith(" sindri-phone:laptop", line, StringComparison.Ordinal);
        Assert.StartsWith("ssh-ed25519 ", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_error_catalogue_codes_are_unique_and_prefixed()
    {
        Assert.Equal(RemoteLinkErrors.All.Count, RemoteLinkErrors.All.Select(static e => e.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.All(RemoteLinkErrors.All, static e => Assert.StartsWith("AW-LINK-", e.Code, StringComparison.Ordinal));
    }
}
