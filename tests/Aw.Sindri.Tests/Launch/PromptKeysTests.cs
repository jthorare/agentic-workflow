using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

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

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken);

        Assert.Equal((CardReplySend.Sent, Line + "\n", ""), (sent, claude.Sent, claude.Box));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("normal")]
    [InlineData("visual")]
    public async Task A_reminder_arrives_whole_too(string mode)
    {
        using var claude = new FakeClaudePrompt(mode);

        Assert.True(await claude.Host.SendLine(_session, Line, TestContext.Current.CancellationToken));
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

        _ = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken);

        Assert.DoesNotContain("Escape", claude.Keys, StringComparer.Ordinal);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("insert")]
    [InlineData("normal")]
    [InlineData("visual")]
    [InlineData("plain")]
    public async Task A_draft_a_person_left_stays_and_nothing_is_typed(string mode)
    {
        using var claude = new FakeClaudePrompt(mode, box: "my own words");

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken);

        Assert.NotEqual(CardReplySend.Sent, sent);
        Assert.Equal(("my own words", mode, ""), (claude.Box, claude.Mode, claude.Sent));
        Assert.Empty(claude.Keys);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_prompt_that_takes_no_letters_gets_no_text_and_no_enter()
    {
        using var claude = new FakeClaudePrompt("stuck");

        var sent = await claude.Host.SendReply(_session, Line, TestContext.Current.CancellationToken);

        Assert.NotEqual(CardReplySend.Sent, sent);
        Assert.DoesNotContain(Line, claude.Keys, StringComparer.Ordinal);
        Assert.DoesNotContain("Enter", claude.Keys, StringComparer.Ordinal);
    }
}
