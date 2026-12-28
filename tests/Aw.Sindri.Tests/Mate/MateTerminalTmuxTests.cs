using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Launch;

namespace Aw.Sindri.Tests.Mate;

/// <summary>Typing into a Mate in tmux reaches only the process that was meant (issue 5668), against a made-up `tmux` that says which process its pane holds.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class MateTerminalTmuxTests : IDisposable
{
    private static readonly MateTarget _mate = new(Rex: null, 7, 100);

    private readonly PrivateTmux _tmux = new();
    private readonly FakeProcessTable _processes = new FakeProcessTable().With(new ProcessEntry(7, 1, "claude", 0, 100));

    private string Log => Path.Combine(_tmux.Scratch, "calls");

    private string Pane => Path.Combine(_tmux.Scratch, "pane");

    public void Dispose() => _tmux.Dispose();

    [Fact(Timeout = 30_000)]
    public async Task Sindri_types_to_the_mate_only_after_it_has_started()
    {
        var start = new FakeMateStart { Awaited = true };
        var terminal = Terminal("7", start: start);

        Assert.Equal(MateSend.Starting, await terminal.Send(_mate, "hello", TestContext.Current.CancellationToken));
        Assert.Empty(Keys());
        start.Reported = true;
        Assert.Equal(MateSend.Delivered, await terminal.Send(_mate, "hello", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_mate_in_the_pane_gets_the_text_and_enter()
    {
        Assert.Equal(MateSend.Delivered, await Terminal("7").Send(_mate, "hello", TestContext.Current.CancellationToken));
        Assert.Equal(2, Keys().Length);
    }

    // why: another Sindri's Mate has the same session name; only the pane's own process tells them apart
    [Theory]
    [InlineData("50")]
    [InlineData("")]
    [InlineData("7", "1")]   // why: tmux keeps the pid of a Mate that ended, and its pane looks the same otherwise (issue 5955)
    public async Task A_mate_that_isnt_in_sindris_own_pane_gets_nothing(string pane, string dead = "0")
    {
        _ = _processes.With(new ProcessEntry(50, 1, "claude", 0, 200));
        var terminal = Terminal(pane, dead: dead);

        Assert.False(await terminal.IsThere(_mate, TestContext.Current.CancellationToken));
        Assert.Equal(MateSend.Refused, await terminal.Send(_mate, "hello", TestContext.Current.CancellationToken));
        Assert.Empty(Keys());
    }

    [Fact]
    public async Task A_mate_below_the_panes_process_counts_and_a_reused_pid_doesnt()
    {
        _ = _processes.With(new ProcessEntry(5, 1, "sh", 0, 90)).With(new ProcessEntry(7, 5, "claude", 0, 100));
        var terminal = Terminal("5");

        Assert.True(await terminal.IsThere(_mate, TestContext.Current.CancellationToken));
        Assert.False(await terminal.IsThere(_mate with { StartTicks = 101 }, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_mate_replaced_after_the_text_gets_no_enter()
    {
        Assert.Equal(MateSend.Uncertain, await Terminal("7", afterText: "50").Send(_mate, "hello", TestContext.Current.CancellationToken));
        _ = Assert.Single(Keys());
    }

    // why: every other chat types through the same code, into the session it was asked for (issue 7040)
    [Fact]
    public async Task Another_session_in_the_pane_gets_the_text_and_enter_in_its_own_terminal()
    {
        var typing = new SessionTyping(Host("7"), _processes);

        Assert.Equal(MateSend.Delivered, await typing.Send("sindri-acme", 7, 100, "hello", TestContext.Current.CancellationToken));
        Assert.Equal(2, Keys().Count(static k => k.Contains("sindri-acme", StringComparison.Ordinal)));
        Assert.False(await typing.IsThere("sindri-acme", 7, 101, TestContext.Current.CancellationToken));
    }

    private string[] Keys() => File.Exists(Log) ? [.. File.ReadAllLines(Log).Where(static l => l.Contains("send-keys", StringComparison.Ordinal))] : [];

    private MateTerminal Terminal(string pane, string? afterText = null, string dead = "0", FakeMateStart? start = null) =>
        new(Host(pane, afterText, dead), new RexCli(new FakeToolRunner(ToolRun.TimedOut), static _ => null, []), _processes, TimeProvider.System, start ?? new FakeMateStart());

    private TmuxSessionHost Host(string pane, string? afterText = null, string dead = "0")
    {
        File.WriteAllText(Pane, pane);
        var script = Path.Combine(_tmux.Scratch, "fake-tmux");
        var replace = afterText is null ? "" : $"printf %s '{afterText}' > '{Pane}'";
        string[] lines =
        [
            $"""printf '%s\n' "$*" >> '{Log}'""",
            """case " $* " in""",
            $"""  *pane_pid*) echo "{dead} $(cat '{Pane}')";;""",
            """  *" display-message "*) echo '0 0';;""",
            """  *" capture-pane "*) printf '\342\224\200\342\224\200\342\224\200\n\342\200\272 \n\342\224\200\342\224\200\342\224\200\n';;""",
            $"""  *" -l "*) : ; {replace}""",
            "  ;;",
            "esac",
            "",
        ];
        _ = ExecutableScript.Write(script, string.Join('\n', lines));
        return new TmuxSessionHost(new TmuxHostOptions(script, "sindri-launch"));
    }
}
