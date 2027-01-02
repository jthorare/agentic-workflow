using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A line reaches a Claude Code agent whose prompt has vim keys, or is said not to have (issue 7089).</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class PromptKeysTests
{
    private const string Line = "hello there";
    private static readonly HostRef _session = new(HostKind.Tmux, "snd-keys");

    [Theory(Timeout = 60_000)]
    [InlineData("insert")]
    [InlineData("normal")]
    [InlineData("visual")]
    [InlineData("plain")]
    [InlineData("insert", true)]
    [InlineData("normal", true)]
    public async Task A_reply_arrives_whole_in_every_mode_of_the_prompt(string mode, bool hidden = false)
    {
        using var claude = new FakeClaudePrompt(mode, hidden: hidden, suggestion: "run the tests now");

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken, idle: static () => true);

        Assert.Equal((CardReplySend.Sent, Line + "\n", ""), (sent, claude.Sent, claude.Box));
    }

    // why: the box scrolls, and the rule above it then has both the hidden rows and the session's name
    [Theory(Timeout = 60_000)]
    [InlineData("")]
    [InlineData("snd-LCH-ffa2edfaad4f370390219938d961eb06")]
    public async Task A_line_too_long_for_the_box_is_submitted(string name)
    {
        using var claude = new FakeClaudePrompt("insert", name: name);
        var line = string.Concat(Enumerable.Repeat("Read the card and its pull request. ", 16)) + "Then drive the checks to green.";

        var sent = await claude.Host.SendReply(_session, line, TestContext.Current.CancellationToken);

        Assert.Equal((CardReplySend.Sent, line + "\n", ""), (sent, claude.Sent, claude.Box));
    }

    // why: a draft that Sindri doesn't see gets the wake typed behind it, and both go out as one message
    [Fact(Timeout = 60_000)]
    public async Task A_long_draft_in_a_named_session_is_left_alone()
    {
        using var claude = new FakeClaudePrompt("insert", box: new string('d', 500));

        Assert.Equal(CardReplySend.Draft, await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken));
        Assert.Empty(claude.Keys);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("normal")]
    [InlineData("visual")]
    public async Task A_reminder_arrives_whole_too(string mode)
    {
        using var claude = new FakeClaudePrompt(mode);

        Assert.True(await claude.Host.SendLine(_session, Line, TestContext.Current.CancellationToken, idle: static () => true));
        Assert.Equal(Line + "\n", claude.Sent);
    }

    // why: Escape stops the agent's turn when the prompt isn't in visual mode
    [Theory(Timeout = 60_000)]
    [InlineData("insert")]
    [InlineData("normal")]
    [InlineData("plain")]
    public async Task Escape_is_pressed_in_visual_mode_only(string mode)
    {
        using var claude = new FakeClaudePrompt(mode);

        _ = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken, idle: static () => true);

        Assert.DoesNotContain("Escape", claude.Keys, StringComparer.Ordinal);
    }

    // why: Escape would stop the turn of an agent that may be at work
    [Fact(Timeout = 60_000)]
    public async Task An_agent_in_visual_mode_whose_turn_may_run_gets_no_key_at_all()
    {
        using var claude = new FakeClaudePrompt("visual");

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken);

        Assert.Equal(CardReplySend.NoLetters, sent);
        Assert.Empty(claude.Keys);
    }

    [Theory(Timeout = 60_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_cards_reply_leaves_visual_mode_only_after_the_turn_was_reported_over(bool over)
    {
        using var claude = new FakeClaudePrompt("visual");
        using var home = new TempHome();
        var files = new FakeLaunchFiles();
        if (over)
        {
            files.EndTurn(A.FirstLaunchId, DateTimeOffset.UnixEpoch);
        }

        var sent = await new TmuxCardReplyTerminal(claude.Host, home.Path, files).Send(A.FirstLaunchId, Line, TestContext.Current.CancellationToken);

        Assert.Equal((over ? CardReplySend.Sent : CardReplySend.NoLetters, over ? Line + "\n" : ""), (sent, claude.Sent));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("insert")]
    [InlineData("normal")]
    [InlineData("visual")]
    [InlineData("plain")]
    public async Task A_draft_a_person_left_stays_and_nothing_is_typed(string mode)
    {
        using var claude = new FakeClaudePrompt(mode, box: "my own words");

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken, idle: static () => true);

        Assert.Equal(CardReplySend.Draft, sent);
        Assert.Equal(("my own words", mode, ""), (claude.Box, claude.Mode, claude.Sent));
        Assert.Empty(claude.Keys);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_prompt_that_takes_no_letters_gets_no_text_and_no_enter()
    {
        using var claude = new FakeClaudePrompt("stuck");

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken, idle: static () => true);

        Assert.Equal(CardReplySend.NoLetters, sent);
        Assert.DoesNotContain(Line, claude.Keys, StringComparer.Ordinal);
        Assert.DoesNotContain("Enter", claude.Keys, StringComparer.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task Enter_is_pressed_only_when_the_box_holds_the_typed_text()
    {
        using var claude = new FakeClaudePrompt("insert", next: "Which one?\n\u276F 1. Yes\n  2. No\n");

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken);

        Assert.Equal(CardReplySend.Unknown, sent);
        Assert.Equal([Line], claude.Keys, StringComparer.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_reminder_gets_enter_only_when_the_box_holds_it()
    {
        using var claude = new FakeClaudePrompt("insert", next: "Which one?\n\u276F 1. Yes\n  2. No\n");

        Assert.False(await claude.Host.SendLine(_session, Line, TestContext.Current.CancellationToken));
        Assert.Equal([Line], claude.Keys, StringComparer.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_box_that_is_gone_after_the_typing_gets_no_enter()
    {
        using var claude = new FakeClaudePrompt("insert", next: "Loading\n");

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken);

        Assert.Equal(CardReplySend.Unknown, sent);
        Assert.Equal([Line], claude.Keys, StringComparer.Ordinal);
    }

    // why: a loaded computer draws a key late; five reads are more than Sindri waits for one letter
    [Theory(Timeout = 60_000)]
    [InlineData("plain", 1)]
    [InlineData("plain", 5)]
    [InlineData("normal", 5)]
    public async Task A_prompt_that_draws_late_gets_the_line_and_no_letter_of_sindris(string mode, int late)
    {
        using var claude = new FakeClaudePrompt(mode, late: late);

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken);

        Assert.Equal((CardReplySend.Sent, Line + "\n", ""), (sent, claude.Sent, claude.Box));
    }

    [Fact(Timeout = 60_000)]
    public async Task A_prompt_that_draws_nothing_keeps_no_letter_of_sindris()
    {
        using var claude = new FakeClaudePrompt("plain", late: 99);

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken);

        Assert.Equal((CardReplySend.NoLetters, "", ""), (sent, claude.Sent, claude.Box));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("plain")]
    [InlineData("insert")]
    [InlineData("normal")]
    public async Task A_read_that_fails_once_is_done_again(string mode)
    {
        using var claude = new FakeClaudePrompt(mode, unread: 1);

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken);

        Assert.Equal((CardReplySend.Sent, Line + "\n", ""), (sent, claude.Sent, claude.Box));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("plain", CardReplySend.NoLetters, "")]
    [InlineData("insert", CardReplySend.Unknown, Line)]
    public async Task A_box_that_was_seen_and_is_never_read_again_gets_no_enter(string mode, CardReplySend expected, string box)
    {
        using var claude = new FakeClaudePrompt(mode, unread: 99);

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken);

        Assert.Equal((expected, "", box), (sent, claude.Sent, claude.Box));
        Assert.DoesNotContain("Enter", claude.Keys, StringComparer.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_line_that_starts_with_an_exclamation_mark_arrives()
    {
        using var claude = new FakeClaudePrompt("insert");

        var sent = await claude.Host.SendReply(_session, "!git status", TestContext.Current.CancellationToken);

        Assert.Equal((CardReplySend.Sent, "!git status\n"), (sent, claude.Sent));
    }

    // why: in a small pane a long line pushes the rule above the box off the screen, and nothing marks the box then
    [Fact(Timeout = 60_000)]
    public async Task A_long_line_that_hides_the_top_of_the_box_is_unknown()
    {
        using var claude = new FakeClaudePrompt("insert", next: "  hello there and so on\n  and on\n\u2500\u2500\u2500\u2500\n  -- INSERT --\n");

        Assert.Equal(CardReplySend.Unknown, await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken));
        Assert.Equal([Line], claude.Keys, StringComparer.Ordinal);
    }
}
