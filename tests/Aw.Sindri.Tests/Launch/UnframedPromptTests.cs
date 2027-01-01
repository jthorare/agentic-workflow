using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// A reply into a prompt without a frame, where a numbered answer looks like a list to pick from (issue 7127). The Codex screens are those of a real Codex 0.162.1
/// (tmux capture-pane -e), with a made-up folder and branch; the queue hint is from its public source.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class UnframedPromptTests : IDisposable
{
    private const string Ask = "  Do you want to proceed?\n\u203a 1. Yes";
    private const string Header = "\n  \u001b[38;2;99;168;248m>_ \u001b[1m\u001b[39mOpenAI Codex\u001b[0;2m (v0.162.1)\u001b[0m\n     \u001b[2m~/code/shop\u001b[0m\n\n\n\n";
    private const string Placeholder = "\u001b[2mAsk Codex to do anything\u001b[0m";
    private const string Model = "  \u001b[38;2;246;226;183mgpt-5.5 medium\u001b[39m \u00b7 \u001b[38;2;171;223;167m~/code/shop\u001b[39m \u00b7 \u001b[38;2;143;179;239mmain\u001b[39m";
    private const string Warnings = "\u26a0 \u001b[38;2;196;167;103m2\u001b[39m \u00b7 \u001b[1mf2\u001b[0m\n";
    private const string Narrow = Model + " \u2026\n";
    private const string Wide = Model + " \u00b7 \u001b[38;2;143;179;239mNo changes\u001b[39m \u00b7 \u001b[38;2;242;181;144mContext 100% left\u001b[39m\n";
    private const string Moved = Model + " \u00b7 \u001b[38;2;143;179;239m+3 -1\u001b[39m \u00b7 \u001b[38;2;242;181;144mContext 99% left\u001b[39m\n";
    private const string Shortcuts = "\u001b[39m  \u001b[1m?\u001b[0m for shortcuts                          " + Warnings;
    private const string Silent = "                                           " + Warnings;   // with text in the box, "? for shortcuts" is gone
    private const string Queue = "  tab to queue message                                      " + Warnings;
    private const string NarrowQueue = "  tab to queue                             " + Warnings;

    private static readonly HostRef _card = new(HostKind.Tmux, "snd-card");

    private readonly PrivateTmux _tmux = new();

    private string Log => Path.Combine(_tmux.Scratch, "calls");

    public void Dispose() => _tmux.Dispose();

    // why: the list's first option reads like the text that was typed, and its other options are off the screen
    [Theory]
    [InlineData("", CardReplySend.NotEntered)]
    [InlineData("\n", CardReplySend.NotEntered)]
    [InlineData("\n  and keep going\n", CardReplySend.Unknown)]   // that is not the typed text
    public async Task A_question_over_a_numbered_answer_gets_no_enter(string rest, CardReplySend became)
    {
        Assert.Equal(became, await Reply("1. Yes", "\u203a \n\n  model \u00b7 dir\n", Ask + rest));
        _ = Assert.Single(Keys());
    }

    // why: with no footer on either screen, nothing tells the box from a list whose other options are off the screen
    [Fact]
    public async Task An_empty_footer_does_not_make_a_numbered_line_ours()
    {
        Assert.Equal(CardReplySend.NotEntered, await Reply("1. Yes", "\u203a \n", Ask));
        _ = Assert.Single(Keys());
    }

    [Theory]
    [InlineData(Narrow, Narrow + Silent)]
    [InlineData(Wide, Wide + Silent)]
    [InlineData(Wide, Moved + Silent)]   // the git state and what is left of the context move by themselves
    [InlineData(Wide, Queue)]   // a working Codex
    [InlineData(Narrow, NarrowQueue)]
    public async Task A_codex_gets_a_text_and_a_numbered_answer_with_enter(string status, string below)
    {
        var before = Codex(Placeholder, status + Shortcuts);
        foreach (var line in new[] { "hello", "1. yes 2. no" })
        {
            File.Delete(Log);
            _ = await Reply(line, before, Codex(line, below));
            Assert.Equal(2, Keys().Length);
        }
    }

    // why: a Codex with its status line switched off shows nothing below a text, and then nothing tells its box from a list
    [Fact]
    public async Task A_codex_without_a_footer_gets_no_enter_and_the_next_text_does_not_join_the_first()
    {
        var holds = Codex("hello", string.Empty);

        Assert.Equal(CardReplySend.NotEntered, await Reply("hello", Codex(Placeholder, Shortcuts), holds));
        _ = Assert.Single(Keys());
        Assert.Equal(CardReplySend.Draft, await Reply("and this", holds, holds));
        _ = Assert.Single(Keys());
    }

    // why: the card's next message goes in once the box is seen empty
    [Theory]
    [InlineData(Placeholder, Shortcuts, true)]
    [InlineData(Placeholder, Wide + Shortcuts, true)]
    [InlineData("hello", "", false)]
    [InlineData("hello", Wide + Silent, false)]
    public async Task A_codex_box_is_empty_without_typed_words(string box, string below, bool empty) =>
        Assert.Equal(empty, await Shown(Codex(box, below)).ShowsEmptyBox(_card, TestContext.Current.CancellationToken));

    [Theory]
    [InlineData("  Continue?\n\u203a Yes\n  No\n")]
    [InlineData("  Continue?\n\u203a 1. Yes\n  2. No\n")]
    [InlineData("\u203a an old message\n\n\u2022 Done.\n")]
    public async Task A_list_and_an_old_message_are_no_empty_box(string screen) =>
        Assert.False(await Shown(screen).ShowsEmptyBox(_card, TestContext.Current.CancellationToken));

    // why: a list without numbers holds the typed text too, and an Enter would confirm it
    [Theory]
    [InlineData("  Continue?\n\u203a Yes\n  No\n", CardReplySend.Unknown)]
    [InlineData("  Continue?\n\u203a Yes\n\n  enter confirm \u00b7 esc skip\n", CardReplySend.NotEntered)]
    public async Task A_list_without_numbers_that_holds_the_text_gets_no_enter(string asked, CardReplySend became)
    {
        Assert.Equal(became, await Reply("Yes", Codex(Placeholder, Narrow + Shortcuts), asked));
        _ = Assert.Single(Keys());
    }

    [Fact]
    public async Task A_draft_in_codex_gets_no_keys()
    {
        var drafted = Codex("half a draft", Narrow + Silent);

        Assert.Equal(CardReplySend.Draft, await Reply("hello", drafted, drafted));
        Assert.Empty(Keys());
    }

    // why: a draft of two paragraphs in a box without a frame has more filled rows under its first blank row than a box can show
    [Fact]
    public async Task A_two_paragraph_draft_in_codex_gets_no_keys()
    {
        var drafted = Codex("first paragraph", "  second paragraph\n  with two rows\n" + Narrow + Silent);

        Assert.Equal(CardReplySend.Draft, await Reply("hello", drafted, drafted));
        Assert.Empty(Keys());
    }

    // why: what was already said has the same mark as the box; with no box on the screen, main (#7538) counts that mark as a draft and sends no Enter
    [Fact]
    public async Task An_old_message_with_no_box_is_a_draft_and_gets_no_keys()
    {
        const string said = "\u203a an old message\n\n\u2022 Done.\n";

        Assert.Equal(CardReplySend.Draft, await Reply("hello", said, said));
        Assert.Empty(Keys());
    }

    [Theory]
    [InlineData("  Hooks need review\n  22 hooks are new or changed.\n  Hooks can run outside the sandbox after you\n  trust them.\n\n\n\u001b[1;7m\u203a 1. Review hooks          \u001b[0m\n  2. Trust all and continue\n  3. Continue without trusting (hooks won't run)\n\n  enter confirm \u00b7 esc skip\n")]
    [InlineData("  Update available \u00b7 0.162.1 \u2192 0.180.0\n  Release notes: https://example.invalid/releases\n\n\u001b[1;7m\u203a 1. Update now (runs `brew upgrade --cask codex`)\u001b[0m\n  2. Skip\n  3. Skip until next version\n\n  enter continue \u00b7 esc skip\n")]
    public async Task A_codex_startup_question_gets_no_keys(string screen)
    {
        Assert.Equal(CardReplySend.Asking, await Reply("hello", screen, screen));
        Assert.Empty(Keys());
    }

    private static string Codex(string box, string below) => Header + "\u001b[1m\u203a\u001b[0m " + box + "\n\n" + below;

    private string[] Keys() => File.Exists(Log) ? [.. File.ReadAllLines(Log).Where(static l => l.Contains("send-keys", StringComparison.Ordinal))] : [];

    // a made-up tmux that shows one screen
    private TmuxSessionHost Shown(string screen)
    {
        var shown = Path.Combine(_tmux.Scratch, "one");
        var script = Path.Combine(_tmux.Scratch, "show-tmux");
        File.WriteAllText(shown, screen);
        _ = ExecutableScript.Write(script, $"cat '{shown}'\n");
        return new TmuxSessionHost(new TmuxHostOptions(script, "none"));
    }

    // a made-up tmux: it shows one screen before the text is typed and another one after it
    private async Task<CardReplySend> Reply(string line, string before, string after)
    {
        var shown = Path.Combine(_tmux.Scratch, "screen");
        var next = Path.Combine(_tmux.Scratch, "next");
        await File.WriteAllTextAsync(shown, before, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(next, after, TestContext.Current.CancellationToken);
        var script = Path.Combine(_tmux.Scratch, "fake-tmux");
        string[] lines =
        [
            $"""printf '%s\n' "$*" >> '{Log}'""",
            """case " $* " in""",
            """  *" display-message "*) echo '0 0';;""",
            $"""  *" capture-pane "*) cat '{shown}';;""",
            $"""  *" -l "*) cp '{next}' '{shown}';;""",
            "esac",
            "",
        ];
        _ = ExecutableScript.Write(script, string.Join('\n', lines));
        return await new TmuxSessionHost(new TmuxHostOptions(script, "none")).SendReply(_card, line, TestContext.Current.CancellationToken);
    }
}
