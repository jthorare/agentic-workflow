using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Launch;
using HostKind = Aw.Sindri.Core.Launch.HostKind;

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

    private string Shown => Path.Combine(_tmux.Scratch, "screen");

    private const string Holding = "───\n› hello\n───\n";

    private const string Question = "  Do you want to proceed?\n❯ 1. Yes\n  2. No\n";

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
        var typing = new SessionTyping(Host("7", shownAfterText: Holding), _processes);

        Assert.Equal(MateSend.Delivered, await typing.Send("sindri-acme", 7, 100, "hello", TestContext.Current.CancellationToken));
        Assert.Equal(2, Keys().Count(static k => k.Contains("sindri-acme", StringComparison.Ordinal)));
        Assert.False(await typing.IsThere("sindri-acme", 7, 101, TestContext.Current.CancellationToken));
    }

    // why: the agent can ask for a permission while the text waits for its Enter, and the Enter would answer it (issue 7040)
    [Fact]
    public async Task A_question_that_appears_in_the_pause_gets_no_enter()
    {
        var typing = new SessionTyping(Host("7", shownAfterText: Holding + Question), _processes);

        Assert.Equal(MateSend.Uncertain, await typing.Send("sindri-acme", 7, 100, "hello", TestContext.Current.CancellationToken));
        _ = Assert.Single(Keys());
    }

    [Fact]
    public async Task The_mate_that_asks_in_the_pause_gets_no_enter_either()
    {
        Assert.Equal(MateSend.Uncertain, await Terminal("7", shownAfterText: Question).Send(_mate, "hello", TestContext.Current.CancellationToken));
        _ = Assert.Single(Keys());
    }

    // why: a box without our text means something else has the keyboard
    [Fact]
    public async Task A_session_whose_box_lost_the_text_gets_no_enter()
    {
        var typing = new SessionTyping(Host("7"), _processes);

        Assert.Equal(MateSend.Uncertain, await typing.Send("sindri-acme", 7, 100, "hello", TestContext.Current.CancellationToken));
        _ = Assert.Single(Keys());
    }

    [Fact]
    public async Task A_screen_that_cant_be_read_gets_no_text()
    {
        var typing = new SessionTyping(Host("7", unreadable: true), _processes);

        Assert.Equal(MateSend.Unreadable, await typing.Send("sindri-acme", 7, 100, "hello", TestContext.Current.CancellationToken));
        Assert.Empty(Keys());
    }

    // why: the Mate, card replies and nudges keep typing into a screen nobody can read, as they did before
    [Fact]
    public async Task The_mate_types_into_a_screen_that_cant_be_read()
    {
        Assert.Equal(MateSend.Sent, await Terminal("7", unreadable: true).Send(_mate, "hello", TestContext.Current.CancellationToken));
        Assert.Equal(2, Keys().Length);
    }

    // why: an Enter goes only into a screen that could be read right before it
    [Fact]
    public async Task A_screen_that_goes_dark_after_the_text_gets_no_enter()
    {
        var typing = new SessionTyping(Host("7", shownAfterText: string.Empty), _processes);

        Assert.Equal(MateSend.Uncertain, await typing.Send("sindri-acme", 7, 100, "hello", TestContext.Current.CancellationToken));
        _ = Assert.Single(Keys());
    }

    // why: with no input box, the text would stay wherever it lands and never be sent
    [Fact]
    public async Task A_screen_without_an_input_box_gets_no_text()
    {
        var typing = new SessionTyping(Host("7", shownBefore: "some other screen\n"), _processes);

        Assert.Equal(MateSend.Unreadable, await typing.Send("sindri-acme", 7, 100, "hello", TestContext.Current.CancellationToken));
        Assert.Empty(Keys());
    }

    // why: a numbered answer in a box without a rule looks like a list to pick from, and it is how an agent's numbered questions are answered
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_numbered_answer_in_an_unframed_box_is_submitted(bool chat)
    {
        var host = Host("7", shownAfterText: Unframed("1. yes 2. no"), shownBefore: Unframed(string.Empty));

        await TypeInto(host, chat, "1. yes 2. no");

        Assert.Equal(2, Keys().Length);
    }

    [Theory]
    [InlineData(false, "1. yes 2. no")]
    [InlineData(true, "1. yes 2. no")]
    [InlineData(false, "1. Yes")]   // why: the question's first option reads like the text
    [InlineData(true, "1. Yes")]
    public async Task A_question_over_a_numbered_answer_gets_no_enter(bool chat, string line)
    {
        var host = Host("7", shownAfterText: "  Do you want to proceed?\n\u203a 1. Yes\n  2. No\n", shownBefore: Unframed(string.Empty));

        await TypeInto(host, chat, line);

        _ = Assert.Single(Keys());
    }

    private static string Unframed(string text) => "\u203a " + text + "\n\n  model \u00b7 dir\n";

    // why: a card reply types without the chat's extra care
    private async Task TypeInto(TmuxSessionHost host, bool chat, string line)
    {
        if (chat)
        {
            _ = await new SessionTyping(host, _processes).Send("sindri-acme", 7, 100, line, TestContext.Current.CancellationToken);
            return;
        }

        _ = await host.SendReply(new HostRef(HostKind.Tmux, "snd-card"), line, TestContext.Current.CancellationToken);
    }

    private string[] Keys() => File.Exists(Log) ? [.. File.ReadAllLines(Log).Where(static l => l.Contains("send-keys", StringComparison.Ordinal))] : [];

    private MateTerminal Terminal(string pane, string? afterText = null, string dead = "0", FakeMateStart? start = null, string? shownAfterText = null, bool unreadable = false) =>
        new(Host(pane, afterText, dead, shownAfterText, unreadable), new RexCli(new FakeToolRunner(ToolRun.TimedOut), static _ => null, []), _processes, TimeProvider.System, start ?? new FakeMateStart());

    private TmuxSessionHost Host(string pane, string? afterText = null, string dead = "0", string? shownAfterText = null, bool unreadable = false, string? shownBefore = null)
    {
        File.WriteAllText(Pane, pane);
        const string empty = "───\n› \n───\n";
        File.WriteAllText(Shown, shownBefore ?? empty);
        var next = Path.Combine(_tmux.Scratch, "next");
        var cleared = Path.Combine(_tmux.Scratch, "cleared");
        File.WriteAllText(next, shownAfterText ?? empty);
        File.WriteAllText(cleared, empty);
        var script = Path.Combine(_tmux.Scratch, "fake-tmux");
        var replace = afterText is null ? "" : $"printf %s '{afterText}' > '{Pane}'";
        string[] lines =
        [
            $"""printf '%s\n' "$*" >> '{Log}'""",
            """case " $* " in""",
            $"""  *pane_pid*) echo "{dead} $(cat '{Pane}')";;""",
            """  *" display-message "*) echo '0 0';;""",
            unreadable ? """  *" capture-pane "*) exit 1;;""" : $"""  *" capture-pane "*) cat '{Shown}';;""",
            shownAfterText is { Length: 0 } ? $"""  *" -l "*) rm '{Shown}'; {replace}""" : $"""  *" -l "*) cp '{next}' '{Shown}'; {replace}""",
            "  ;;",
            $"""  *" Enter "*) cp '{cleared}' '{Shown}';;""",
            "esac",
            "",
        ];
        _ = ExecutableScript.Write(script, string.Join('\n', lines));
        return new TmuxSessionHost(new TmuxHostOptions(script, "sindri-launch"));
    }
}
