using Aw.Kernel.Testing;
using Aw.Transcripts.Core;
using Aw.Transcripts.Core.Ports;
using Aw.Transcripts.Testing;
using Aw.Transcripts.Tests.Fixtures;

namespace Aw.Transcripts.Tests.Corpus;

/// <summary>The last message of a session, and where and when its conversation began (issue 6762), for every agent.</summary>
[Lane(TestLane.Integration)]
public sealed class LastReplyTests : IDisposable
{
    private const string Id = "11111111-1111-4111-8111-111111111111";

    private static readonly DateTimeOffset _t = StandardCorpus.Start;

    private readonly TempRoots _roots = new();

    public void Dispose() => _roots.Dispose();

    private async Task<AgentReply?> Read(string id = Id, TranscriptProvider? provider = null) => await _roots.Corpus().Of(id, provider, TestContext.Current.CancellationToken);

    private void Claude(params string[] lines) => _ = _roots.Write($"claude/projects/-work/{Id}.jsonl", _t.AddHours(1), lines);

    // prompt, text, tool, text, tool, text: what a step of any agent leaves behind
    private void Worked(string agent)
    {
        switch (agent)
        {
            case "claude-code":
                Claude(ClaudeLines.Bookkeeping(), ClaudeLines.User("Plan it.", _t), ClaudeLines.Assistant(_t.AddSeconds(1), "I'll look around.", "Read"), ClaudeLines.ToolResult(_t.AddSeconds(2), "ok"),
                    ClaudeLines.Assistant(_t.AddSeconds(3), "Found it."), ClaudeLines.Assistant(_t.AddSeconds(4), text: null, "Bash"), ClaudeLines.ToolResult(_t.AddSeconds(5), "ok"),
                    ClaudeLines.Assistant(_t.AddSeconds(6), "Which format do you want?"));
                break;
            case "codex":
                _ = _roots.Write($"codex/sessions/2026/11/01/rollout-2026-11-01T10-00-00-{Id}.jsonl", _t.AddHours(1),
                    CodexLines.Meta(_t, Id, StandardCorpus.Repo), CodexLines.UserMessage(_t, "Plan it."), CodexLines.Said(_t.AddSeconds(1), "I'll look around."), CodexLines.Call(_t.AddSeconds(2), "shell"),
                    CodexLines.CallOutput(_t.AddSeconds(2), "ok"), CodexLines.Said(_t.AddSeconds(3), "Found it."), CodexLines.Call(_t.AddSeconds(4), "shell"), CodexLines.CallOutput(_t.AddSeconds(5), "ok"),
                    CodexLines.Said(_t.AddSeconds(6), "Which format do you want?"));
                break;
            case "cursor":
                _ = _roots.Write($"cursor/projects/work-alpha/agent-transcripts/{Id}/{Id}.jsonl", _t.AddHours(1),
                    CursorLines.User("Plan it."), CursorLines.Assistant("I'll look around.", "Read"), CursorLines.Assistant("Found it.", "Shell"), CursorLines.Assistant("Which format do you want?"), CursorLines.TurnEnded());
                break;
            default:
                AntigravitySteps.Write(_roots, Id, StandardCorpus.Repo, AntigravitySteps.User("Plan it.", _t), AntigravitySteps.Said("I'll look around.", _t.AddSeconds(1)), AntigravitySteps.Call("view_file", _t.AddSeconds(2)),
                    AntigravitySteps.Said("Found it.", _t.AddSeconds(3)), AntigravitySteps.Call("run_command", _t.AddSeconds(4)), AntigravitySteps.Said("Which format do you want?", _t.AddSeconds(6)));
                break;
        }
    }

    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("cursor")]
    [InlineData("antigravity")]
    public async Task Only_the_text_after_the_last_tool_use_is_the_last_message(string agent)
    {
        Worked(agent);

        Assert.Equal("Which format do you want?", (await Read())?.Text);
    }

    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("antigravity")]
    public async Task The_reply_says_where_and_when_the_conversation_began(string agent)
    {
        Worked(agent);

        Assert.Equal((StandardCorpus.Repo, _t), ((await Read())?.Folder, (await Read())?.BeganAt));
    }

    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("cursor")]
    [InlineData("antigravity")]
    public async Task A_session_is_found_by_its_own_whole_id(string agent)
    {
        Worked(agent);

        Assert.NotNull(await Read(Id));
        Assert.All([await Read(Id[^12..]), await Read(Id[1..]), await Read("-" + Id), await Read("")], Assert.Null);
    }

    [Theory]
    [InlineData("claude-code", "codex")]
    [InlineData("codex", "claude-code")]
    [InlineData("cursor", "claude-code")]
    [InlineData("antigravity", "cursor")]
    public async Task A_session_is_found_among_those_of_its_own_agent(string agent, string another)
    {
        Worked(agent);

        Assert.NotNull(await Read(provider: Provider(agent)));
        Assert.Null(await Read(provider: Provider(another)));
    }

    private static TranscriptProvider Provider(string name) => TranscriptProviderNames.TryParse(name, out var provider) ? provider : throw new ArgumentException(name, nameof(name));

    [Fact]
    public async Task A_cursor_conversation_names_no_folder()
    {
        Worked("cursor");

        Assert.Null((await Read())?.Folder);
    }

    [Fact]
    public async Task An_antigravity_conversation_without_times_or_summary_does_not_say_when_or_where_it_began()
    {
        AntigravitySteps.Write(_roots, Id, folder: null, AntigravitySteps.User("Plan it.", at: null), AntigravitySteps.Said("Done.", at: null));

        Assert.Equal(new AgentReply("Done.", Folder: null, BeganAt: null), await Read());
    }

    [Fact]
    public async Task Texts_with_no_tool_use_between_them_are_one_message()
    {
        Claude(ClaudeLines.User("Plan it.", _t), ClaudeLines.Assistant(_t, "Early.", "Read"), ClaudeLines.Assistant(_t, "Which format?"), ClaudeLines.Assistant(_t, "CSV or JSON."));

        Assert.Equal("Which format?\nCSV or JSON.", (await Read())?.Text);
    }

    [Fact]
    public async Task With_nothing_said_after_the_last_tool_use_or_prompt_the_text_before_it_answers()
    {
        Claude(ClaudeLines.User("Plan it.", _t), ClaudeLines.Assistant(_t, "Early.", "Read"), ClaudeLines.Assistant(_t, "All done."), ClaudeLines.Assistant(_t, text: null, "Bash"), ClaudeLines.User("Thanks.", _t));

        Assert.Equal("All done.", (await Read())?.Text);
    }

    [Fact]
    public async Task A_tool_result_longer_than_the_tail_does_not_hide_the_message_before_it()
    {
        Claude(ClaudeLines.User("Plan it.", _t), ClaudeLines.Assistant(_t.AddSeconds(1), "All done.", "Read"), ClaudeLines.ToolResult(_t.AddSeconds(2), new string('x', 5 * 1024 * 1024)));

        Assert.Equal(new AgentReply("All done.", StandardCorpus.Repo, _t), await Read());
    }

    [Fact]
    public async Task A_long_conversation_still_says_where_and_when_it_began()
    {
        Claude(ClaudeLines.Bookkeeping(), ClaudeLines.User("Plan it.", _t, cwd: "/work/first"), ClaudeLines.ToolResult(_t.AddMinutes(1), new string('x', 5 * 1024 * 1024)), ClaudeLines.Assistant(_t.AddMinutes(2), "Done."));

        Assert.Equal(new AgentReply("Done.", "/work/first", _t), await Read());
    }
}
