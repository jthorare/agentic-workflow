using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Mate;

// Screens of a real Codex 0.162.1, captured with their styles (tmux capture-pane -e); folder and branch are made up (issue 7040).
public sealed partial class SessionTypingScreenTests
{
    private const string Header = "\n  \u001b[38;2;99;168;248m>_ \u001b[1m\u001b[39mOpenAI Codex\u001b[0;2m (v0.162.1)\u001b[0m\n     \u001b[2m~/code/shop\u001b[0m\n\n\n\n";
    private const string Placeholder = "\u001b[2mAsk Codex to do anything\u001b[0m";
    private const string Model = "  \u001b[38;2;246;226;183mgpt-5.5 medium\u001b[39m \u00b7 \u001b[38;2;171;223;167m~/code/shop\u001b[39m \u00b7 \u001b[38;2;143;179;239mmain\u001b[39m";
    private const string Warnings = "\u26a0 \u001b[38;2;196;167;103m2\u001b[39m \u00b7 \u001b[1mf2\u001b[0m";
    private const string Narrow = Model + " \u2026\n";
    private const string Wide = Model + " \u00b7 \u001b[38;2;143;179;239mNo changes\u001b[39m \u00b7 \u001b[38;2;242;181;144mContext 100% left\u001b[39m\n";
    private const string Shortcuts = "\u001b[39m  \u001b[1m?\u001b[0m for shortcuts                          " + Warnings + "\n";

    // why: with text in the box, Codex no longer names "? for shortcuts" under its status row
    private const string Silent = "                                           " + Warnings + "\n";

    [Fact]
    public async Task A_card_skill_is_submitted_only_after_codex_shows_it()
    {
        const string Skill = "$prChampion 42";
        var host = Host(shownAfterText: Codex(Skill, Narrow, Silent), shownBefore: Codex(Placeholder, Narrow, Shortcuts));
        var terminal = new TmuxCardReplyTerminal(host, _tmux.Scratch, new FakeLaunchFiles());

        var sent = await terminal.SendCodexSkill(A.FirstLaunchId, Skill, TestContext.Current.CancellationToken);

        Assert.Equal(CardReplySend.Sent, sent);
        var keys = Keys();
        Assert.Equal(2, keys.Length);
        Assert.Contains(Skill, keys[0], StringComparison.Ordinal);
        Assert.Contains("Enter", keys[1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("question")]
    [InlineData("unreadable")]
    public async Task A_card_skill_leaves_a_blocked_codex_terminal_untouched(string obstacle)
    {
        var screen = obstacle switch
        {
            "draft" => Codex("in progress", Narrow, Silent),
            "question" => "  Continue?\n› 1. Yes\n  2. No\n",
            _ => "no prompt",
        };
        var terminal = new TmuxCardReplyTerminal(Host(shownBefore: screen), _tmux.Scratch, new FakeLaunchFiles());

        var sent = await terminal.SendCodexSkill(A.FirstLaunchId, "$prChampion 42", TestContext.Current.CancellationToken);

        Assert.True(sent is CardReplySend.Draft or CardReplySend.Asking or CardReplySend.Refused);
        Assert.Empty(Keys());
    }

    [Theory]
    [InlineData(Narrow)]
    [InlineData(Wide)]
    public async Task An_idle_codex_gets_the_text_and_enter(string status)
    {
        var typing = new SessionTyping(Host(shownAfterText: Codex("hello", status, Silent), shownBefore: Codex(Placeholder, status, Shortcuts)), _processes);

        Assert.Equal(MateSend.Delivered, await Send(typing, "hello"));
        Assert.Equal(2, Keys().Length);
    }

    [Fact]
    public async Task A_half_written_draft_in_codex_gets_no_keys()
    {
        var typing = new SessionTyping(Host(shownBefore: Codex("half a draft", Narrow, Silent)), _processes);

        Assert.Equal(MateSend.Draft, await Send(typing, "hello"));
        Assert.Empty(Keys());
    }

    [Theory]
    [InlineData("  Hooks need review\n  22 hooks are new or changed.\n  Hooks can run outside the sandbox after you\n  trust them.\n\n\n\u001b[1;7m\u203a 1. Review hooks          \u001b[0m\n  2. Trust all and continue\n  3. Continue without trusting (hooks won't run)\n\n  enter confirm \u00b7 esc skip\n")]
    [InlineData("  Update available \u00b7 0.162.1 \u2192 0.180.0\n  Release notes: https://example.invalid/releases\n\n\u001b[1;7m\u203a 1. Update now (runs `brew upgrade --cask codex`)\u001b[0m\n  2. Skip\n  3. Skip until next version\n\n  enter continue \u00b7 esc skip\n")]
    public async Task A_codex_startup_question_gets_no_keys(string screen)
    {
        var typing = new SessionTyping(Host(shownBefore: screen), _processes);

        Assert.Equal(MateSend.Asking, await Send(typing, "hello"));
        Assert.Empty(Keys());
    }

    // why: the status row shows git state and what is left of the context too, and those move while the text waits for its Enter
    [Fact]
    public async Task A_status_that_moves_after_the_typing_still_gets_enter()
    {
        var after = Codex("hello", Wide.Replace("Context 100% left", "Context 99% left", StringComparison.Ordinal), Silent);
        var typing = new SessionTyping(Host(shownAfterText: after, shownBefore: Codex(Placeholder, Wide, Shortcuts)), _processes);

        Assert.Equal(MateSend.Delivered, await Send(typing, "hello"));
        Assert.Equal(2, Keys().Length);
    }

    // why: a list's hint stands where the status row does
    [Fact]
    public async Task A_pick_lists_hint_is_not_taken_for_the_status_row()
    {
        var after = "  Continue?\n\u001b[1m\u203a\u001b[0m hello\n\n  enter confirm \u00b7 esc skip\n";
        var typing = new SessionTyping(Host(shownAfterText: after, shownBefore: Codex(Placeholder, Narrow, Shortcuts)), _processes);

        Assert.Equal(MateSend.Uncertain, await Send(typing, "hello"));
        _ = Assert.Single(Keys());
    }

    // why: while a task runs, text in the box replaces the status row with the hint how to queue it
    [Theory]
    [InlineData(Wide, "  tab to queue message                                      " + Warnings + "\n")]
    [InlineData(Narrow, "  tab to queue                             " + Warnings + "\n")]
    [InlineData(Wide, "  ctrl + q to queue message \u00b7 Plan mode\n")]
    [InlineData("", "  tab to queue message\n")]   // the status line is switched off: no model under the box before the typing
    public async Task A_working_codex_gets_the_text_and_enter(string status, string hint)
    {
        var typing = new SessionTyping(Host(shownAfterText: Codex("hello", hint, string.Empty), shownBefore: Codex(Placeholder, status, Shortcuts)), _processes);

        Assert.Equal(MateSend.Delivered, await Send(typing, "hello"));
        Assert.Equal(2, Keys().Length);
    }

    private static string Codex(string box, string status, string hints) => Header + "\u001b[1m\u203a\u001b[0m " + box + "\n\n" + status + hints;
}
