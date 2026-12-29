using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>ps's rows become the current user's live processes (collector spec §4.1 step 1, macOS).</summary>
public sealed class PsOutputTests
{
    private static IReadOnlyList<PsRow> Rows(int uid = 501) => PsOutput.Parse(File.ReadAllText(Path.Combine(SessionFixtures.Macos, "ps.txt")), uid);

    [Fact, Trait("Lane", "unit")]
    public void Rows_hold_the_users_live_processes_and_skip_zombies_and_other_users()
    {
        var pids = Rows().Select(static r => r.Pid).ToList();

        Assert.DoesNotContain(1, pids);     // root's
        Assert.DoesNotContain(669, pids);   // root's, with a space in its name
        Assert.DoesNotContain(759, pids);   // a zombie
        Assert.Contains(8184, pids);
        Assert.Equal([1, 669], Rows(uid: 0).Select(static r => r.Pid));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_row_gives_its_parent_its_command_with_spaces_and_its_start_as_epoch_seconds()
    {
        var claude = Rows().Single(static r => r.Pid == 8184);
        var npm = Rows().Single(static r => r.Pid == 10075);

        Assert.Equal((7869, "claude", new DateTimeOffset(2026, 10, 21, 15, 15, 58, TimeSpan.Zero).ToUnixTimeSeconds()), (claude.ParentPid, claude.Command, claude.StartTicks));
        Assert.Equal("npm exec xcodebuildmcp@2.3.0 mcp", npm.Command);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_terminal_is_a_nonzero_tty_and_no_terminal_is_zero()
    {
        Assert.NotEqual(0, Rows().Single(static r => r.Pid == 8184).Tty);   // ttys000
        Assert.Equal(0, Rows().Single(static r => r.Pid == 5390).Tty);      // ??
    }

    [Fact, Trait("Lane", "unit")]
    public void Arguments_ask_ps_for_tdev_instead_of_tty()
    {
        Assert.Equal(["-axww", "-o", "pid=,ppid=,uid=,stat=,tdev=,lstart=,comm="], PsOutput.Arguments);
        Assert.DoesNotContain(PsOutput.Arguments, static a => a.Contains("tty=", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void Tdev_major_minor_pairs_produce_distinct_deterministic_nonzero_tty_values()
    {
        var output = string.Join('\n', [
            "  101     1   501 Ss   ??           Wed Oct 21 15:15:58 2026 /bin/zsh",
            "  102     1   501 S+   16/0         Wed Oct 21 15:15:58 2026 claude",
            "  103     1   501 S+   16/1         Wed Oct 21 15:15:58 2026 claude",
            "  104     1   501 S+   15/0         Wed Oct 21 15:15:58 2026 codex",
            "  105     1   501 S+   0/0          Wed Oct 21 15:15:58 2026 console-agent",
            "  106     1   501 S+   0/1          Wed Oct 21 15:15:58 2026 console-other",
            "  107     1   501 S+   255/16777215 Wed Oct 21 15:15:58 2026 high-dev",
            "  108     1   501 S+   ttys000      Wed Oct 21 15:15:58 2026 legacy-zero",
            "  109     1   501 S+   ttys001      Wed Oct 21 15:15:58 2026 legacy-one",
        ]);

        var first = PsOutput.Parse(output, 501).ToDictionary(static r => r.Pid, static r => r.Tty);
        var second = PsOutput.Parse(output, 501).ToDictionary(static r => r.Pid, static r => r.Tty);

        Assert.Equal(first, second);
        Assert.Equal(9, first.Count);
        Assert.Equal(0, first[101]);
        Assert.All(first.Where(static pair => pair.Key != 101), static pair => Assert.True(pair.Value > 0));
        int[] tdevValues = [first[102], first[103], first[104], first[105], first[106], first[107]];
        Assert.Equal(tdevValues.Length, tdevValues.Distinct().Count());
        Assert.NotEqual(first[108], first[109]);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("/0")]
    [InlineData("16/")]
    [InlineData("-1/0")]
    [InlineData("16/-1")]
    [InlineData("16/0/1")]
    [InlineData("9999999999/0")]
    [InlineData("512/0")]
    public void Malformed_or_overflowing_tdev_values_still_produce_a_positive_tty(string tdev)
    {
        var row = Assert.Single(PsOutput.Parse("  101     1   501 S+   " + tdev + " Wed Oct 21 15:15:58 2026 claude", 501));

        Assert.True(row.Tty > 0);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("not a ps line at all")]
    [InlineData("  12  1  501 S ?? Wed Oct 21 15:12:13 2026")]
    [InlineData("  12  1  501 S ?? Fri Foo 21 15:12:13 2026 /bin/x")]
    public void Lines_that_are_not_rows_are_skipped(string line) => Assert.Empty(PsOutput.Parse(line, 501));
}
