using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Transcripts.Core.Sessions;
using Aw.Transcripts.Core.Turns;
using Aw.Transcripts.Tests.Fixtures;

namespace Aw.Transcripts.Tests.Providers;

/// <summary>A message typed while Claude Code works is stored as an attachment, not as a user line (issue 5668).</summary>
[Lane(TestLane.Integration)]
public sealed class ClaudeQueuedMessageTests : IDisposable
{
    private static readonly DateTimeOffset _t = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private readonly TempRoots _roots = new();

    [Fact]
    public async Task A_message_typed_while_the_agent_works_is_a_human_turn()
    {
        var read = await Read(
            ClaudeLines.User("start", _t),
            ClaudeLines.Assistant(_t.AddSeconds(1), "Working."),
            ClaudeLines.Queued(Wire.Texts("typed as", "blocks"), _t.AddSeconds(2)),
            ClaudeLines.Assistant(_t.AddSeconds(3), "Seen."),
            ClaudeLines.Queued("typed as a string", _t.AddSeconds(4)));

        Assert.Equal(["start", "Working.", "typed as\nblocks", "Seen.", "typed as a string"], read.Turns.Select(static t => t.Text), StringComparer.Ordinal);
        Assert.Equal(3, read.Session.HumanTurns);
        Assert.Equal(0, read.SkippedLines);
    }

    [Fact]
    public async Task What_the_harness_queues_is_no_human_turn()
    {
        var read = await Read(
            ClaudeLines.User("start", _t),
            ClaudeLines.Queued("a reminder", _t.AddSeconds(1), static a => a["isMeta"] = true),
            ClaudeLines.Queued("a peer's message", _t.AddSeconds(2), static a => a["origin"] = new JsonObject { ["kind"] = "peer" }),
            ClaudeLines.Queued("no origin at all", _t.AddSeconds(3), static a => a.Remove("origin")),
            ClaudeLines.Queued("a task ended", _t.AddSeconds(4), static a => a["commandMode"] = "task-notification"),
            ClaudeLines.Queued("another attachment", _t.AddSeconds(5), static a => a["type"] = "hook_success"),
            ClaudeLines.Queued("<system-reminder>x</system-reminder>", _t.AddSeconds(6)),
            ClaudeLines.Queued("a subagent's", _t.AddSeconds(7), line: static l => l["isSidechain"] = true),
            ClaudeLines.Queued("a script's", _t.AddSeconds(8), line: static l => l["entrypoint"] = "sdk-cli"),
            ClaudeLines.Queued(42, _t.AddSeconds(9)));

        Assert.Equal(["start"], read.Turns.Where(static t => t.Role == TurnRole.Human).Select(static t => t.Text), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_secret_in_a_queued_message_is_scrubbed()
    {
        const string Key = "ghp_" + "abcdefghijklmnopqrstuvwxyz0123456789";

        var read = await Read(ClaudeLines.Queued($"use {Key} please", _t));

        var turn = Assert.Single(read.Turns);
        Assert.DoesNotContain(Key, turn.Text, StringComparison.Ordinal);
        Assert.Contains("[REDACTED", turn.Text, StringComparison.Ordinal);
    }

    public void Dispose() => _roots.Dispose();

    private async Task<SessionTranscript> Read(params string[] lines)
    {
        _ = _roots.Write("claude/projects/-work-alpha/queued.jsonl", _t.AddHours(1), lines);
        var corpus = _roots.Corpus();
        var session = Assert.Single((await corpus.ListSessions(new SessionQuery(_t), CancellationToken.None)).Value);
        return (await corpus.ReadSession(session.Ref, CancellationToken.None)).Value;
    }
}
