using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Launch;

/// <summary>When an agent's input box counts as empty.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class EmptyBoxTests
{
    [Theory(Timeout = 60_000)]
    [InlineData("codex", "You can press Esc to interrupt the build.\n", "› \u001b[2mAsk Codex to do anything\u001b[0m", true)]
    [InlineData("codex", "• Working (10s • esc to interrupt)\n", "› ", false)]
    [InlineData("antigravity", "", ">", true)]
    [InlineData("antigravity", "", "> Try \"run the tests\"", false)]
    public async Task Only_the_live_prompt_proves_idle(string provider, string above, string box, bool idle)
    {
        using var home = new TempHome();
        var terminal = Captured(home.Path, above + "\n────\n" + box + "\n────\n? for shortcuts\n");
        Assert.Equal(idle, await terminal.HasIdlePrompt(A.FirstLaunchId, AgentId.From(provider), TestContext.Current.CancellationToken));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("› new draft")]
    [InlineData("> Try \"run the tests\"")]
    public async Task A_draft_visible_at_send_time_prevents_typing(string box)
    {
        using var home = new TempHome();
        var terminal = Captured(home.Path, "────\n" + box + "\n────\n? for shortcuts\n");
        Assert.Equal(CardReplySend.Draft, await terminal.Send(A.FirstLaunchId, "wake", TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(home.Path, "typed")));
    }

    private static TmuxCardReplyTerminal Captured(string home, string screen)
    {
        var script = Path.Combine(home, "tmux");
        File.WriteAllText(Path.Combine(home, "screen"), screen);
        _ = ExecutableScript.Write(script, $"cd '{home}'\ncase \" $* \" in *' display-message '*) echo '0 0';; *' capture-pane '*) cat screen;; *) touch typed;; esac");
        return new TmuxCardReplyTerminal(new TmuxSessionHost(new TmuxHostOptions(script, "private")), home, new FakeLaunchFiles());
    }

    [Theory(Timeout = 60_000)]
    [InlineData("", true)]
    [InlineData("my own words", false)]
    public async Task Only_a_box_without_typed_words_is_empty(string box, bool empty)
    {
        using var claude = new FakeClaudePrompt("insert", box: box, suggestion: "run the tests now");
        using var home = new TempHome();

        Assert.Equal(empty, await new TmuxCardReplyTerminal(claude.Host, home.Path, new FakeLaunchFiles()).HasEmptyBox(A.FirstLaunchId, TestContext.Current.CancellationToken));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("Which model?\n\u276F Large\n  Small\n")]
    [InlineData("\u2500\u2500\u2500\n\u276F \n\u2500\u2500\u2500\nWhich model?\n  \u276F Large\n    Small\n")]
    [InlineData("\u2500\u2500\u2500\n\u203A \n\u2500\u2500\u2500\n")]
    [InlineData("Loading\n")]
    public async Task Another_screen_is_no_empty_box(string screen)
    {
        using var claude = new FakeClaudePrompt("insert", next: screen);
        var session = new HostRef(HostKind.Tmux, "snd-keys");
        _ = await claude.Host.SendLine(session, "/model", TestContext.Current.CancellationToken);

        Assert.False(await claude.Host.ShowsEmptyBox(session, TestContext.Current.CancellationToken));
    }

    // a resumed Claude Code reports its start while its screen is still blank (issue 7124)
    [Theory(Timeout = 60_000)]
    [InlineData("\n\n\n", false)]
    [InlineData("Loading\n", false)]
    [InlineData("\u2500\u2500\u2500\n\u276F \n\u2500\u2500\u2500\n", true)]
    [InlineData("Resume this session?\n\u276F 1. From a summary\n  2. As it is\n", true)]
    public async Task An_agent_has_drawn_once_its_box_or_a_question_shows(string screen, bool drawn)
    {
        using var claude = new FakeClaudePrompt("insert", next: screen);
        var session = new HostRef(HostKind.Tmux, "snd-keys");
        _ = await claude.Host.SendLine(session, "/model", TestContext.Current.CancellationToken);

        Assert.Equal(drawn, await claude.Host.ShowsBoxOrQuestion(session, TestContext.Current.CancellationToken));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("\u2500\u2500\u2500\n\u276F go on\n\u2500\u2500\u2500\n", true)]
    [InlineData("\u2500\u2500\u2500\n\u276F \n\u2500\u2500\u2500\n", false)]
    [InlineData("go on\n", false)]
    public async Task A_typed_line_is_seen_only_in_the_box(string screen, bool holds)
    {
        using var claude = new FakeClaudePrompt("insert", next: screen);
        var session = new HostRef(HostKind.Tmux, "snd-keys");
        _ = await claude.Host.SendLine(session, "/model", TestContext.Current.CancellationToken);

        Assert.Equal(holds, await claude.Host.BoxHolds(session, "go on", TestContext.Current.CancellationToken));
    }
}
