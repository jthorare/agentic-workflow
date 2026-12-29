using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Launch.Usage;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary><see cref="MateLimits"/> catches Claude Code's local-proxy outage (<c lang="text">API Error: 400 unknown provider for model</c>) from its JSONL transcript too, even when the hook file was not touched.</summary>
[Lane(TestLane.Integration)]
public sealed class MateLimitsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-mate-limits-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Synthetic_proxy_outage_400_in_claude_transcript_trips_limit_and_next_prompt_clears_it()
    {
        var (home, mateDir, projects) = MakeDirs();
        var transcript = Path.Combine(projects, "mate-proj", "session-1.jsonl");
        var started = new DateTimeOffset(2020, 1, 1, 10, 0, 0, TimeSpan.Zero);

        File.WriteAllLines(transcript,
        [
            UserLine(mateDir, "2020-01-01T10:01:00Z", "ship it"),
            """{"type":"assistant","timestamp":"2020-01-01T10:01:05Z","isApiErrorMessage":true,"message":{"model":"<synthetic>","role":"assistant","content":[{"type":"text","text":"API Error: 400 unknown provider for model claude-opus-4-6"}]}}""",
        ]);

        var limits = new MateLimits(new MateFolder(new FakeSindriHome(home)), new NeverCodex(), new ClaudeLimits([projects]));
        Assert.True(limits.Hit(AgentId.From("claude-code"), started));

        File.AppendAllLines(transcript, ["""{"type":"user","timestamp":"2020-01-01T10:02:00Z","message":{"role":"user","content":"try again"}}"""]);
        Assert.False(limits.Hit(AgentId.From("claude-code"), started));
    }

    [Fact]
    public void Stale_outage_before_resume_does_not_retrigger_after_metadata_update()
    {
        var (home, mateDir, projects) = MakeDirs();
        var transcript = Path.Combine(projects, "mate-proj", "session-2.jsonl");
        var resumedAt = new DateTimeOffset(2020, 1, 1, 12, 0, 0, TimeSpan.Zero);

        File.WriteAllLines(transcript,
        [
            UserLine(mateDir, "2020-01-01T10:00:00Z", "old prompt"),
            """{"type":"assistant","timestamp":"2020-01-01T10:00:05Z","isApiErrorMessage":true,"message":{"model":"<synthetic>","role":"assistant","content":[{"type":"text","text":"API Error: 400 unknown provider for model claude-opus-4-6"}]}}""",
            """{"type":"file-history-snapshot","timestamp":"2020-01-01T12:00:05Z"}""",
        ]);

        var limits = new MateLimits(new MateFolder(new FakeSindriHome(home)), new NeverCodex(), new ClaudeLimits([projects]));
        Assert.False(limits.Hit(AgentId.From("claude-code"), resumedAt));
    }

    [Fact]
    public void Normal_assistant_prose_and_subagent_outage_do_not_trip_claude_limit()
    {
        var (home, mateDir, projects) = MakeDirs();
        var projectDir = Path.Combine(projects, "mate-proj");
        var subagents = Path.Combine(projectDir, "session-3", "subagents");
        _ = Directory.CreateDirectory(subagents);
        var started = new DateTimeOffset(2020, 1, 1, 10, 0, 0, TimeSpan.Zero);

        File.WriteAllLines(Path.Combine(projectDir, "session-3.jsonl"),
        [
            UserLine(mateDir, "2020-01-01T10:01:00Z", "what happened?"),
            """{"type":"assistant","timestamp":"2020-01-01T10:01:05Z","message":{"model":"claude-opus-4-6","role":"assistant","content":[{"type":"text","text":"API Error: 400 unknown provider for model is what the proxy returned."}]}}""",
        ]);
        File.WriteAllLines(Path.Combine(subagents, "agent-1.jsonl"),
        [
            UserLine(mateDir, "2020-01-01T10:01:10Z", "subagent task"),
            """{"type":"assistant","timestamp":"2020-01-01T10:01:15Z","isApiErrorMessage":true,"message":{"model":"<synthetic>","role":"assistant","content":[{"type":"text","text":"API Error: 400 unknown provider for model claude-opus-4-6"}]}}""",
        ]);

        var limits = new MateLimits(new MateFolder(new FakeSindriHome(home)), new NeverCodex(), new ClaudeLimits([projects]));
        Assert.False(limits.Hit(AgentId.From("claude-code"), started));
    }

    private (string Home, string MateDir, string Projects) MakeDirs()
    {
        var home = Path.Combine(_root, "home");
        var mateDir = Path.Combine(home, "mate");
        var projects = Path.Combine(_root, "projects");
        _ = Directory.CreateDirectory(mateDir);
        _ = Directory.CreateDirectory(Path.Combine(projects, "mate-proj"));
        return (home, mateDir, projects);
    }

    private static string UserLine(string cwd, string timestamp, string content) =>
        $$$"""{"type":"user","timestamp":"{{{timestamp}}}","cwd":"{{{cwd.Replace("\\", "\\\\", StringComparison.Ordinal)}}}","message":{"role":"user","content":"{{{content}}}"}}""";

    private sealed class NeverCodex : ICodexLimits
    {
        public bool Stopped(string worktree, DateTimeOffset since) => false;
    }
}
