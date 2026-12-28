using Aw.Kernel.Testing;
using Aw.Transcripts.Core;
using Aw.Transcripts.Core.Refs;
using Aw.Transcripts.Core.Sessions;
using Aw.Transcripts.Tests.Fixtures;

namespace Aw.Transcripts.Tests.Corpus;

[Lane(TestLane.Integration)]
public sealed class FileCorpusTests : IDisposable
{
    private static readonly DateTimeOffset _t = new(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);
    private readonly TempRoots _roots = new();

    [Fact]
    public async Task The_last_reply_of_a_session_is_found_by_its_id()
    {
        _ = StandardFiles.Write(_roots);

        Assert.Equal("Shipped.", (await _roots.Corpus().Of("fork", provider: null, CancellationToken.None))?.Text);
        Assert.Null(await _roots.Corpus().Of("no-such-session", provider: null, CancellationToken.None));
    }

    [Fact]
    public async Task A_file_longer_than_the_tail_still_gives_its_last_reply()
    {
        var filler = ClaudeLines.ToolResult(_t, new string('x', 1024 * 1024));
        _ = _roots.Write("claude/projects/-work-long/long.jsonl", _t,
            [filler, filler, filler, filler, filler, ClaudeLines.Assistant(_t, "Which one do you want?")]);

        Assert.Equal("Which one do you want?", (await _roots.Corpus().Of("long", provider: null, CancellationToken.None))?.Text);
    }

    [Fact]
    public async Task Antigravity_reads_humans_replies_and_tool_names_and_skips_malformed_steps()
    {
        var path = Path.Combine(_roots.Root, "11111111-2222-3333-4444-555555555555.db");
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            db.Open();
            using var sql = db.CreateCommand();
            sql.CommandText = "CREATE TABLE steps(idx INTEGER,step_type INTEGER,step_format INTEGER,step_payload BLOB);"
                + "INSERT INTO steps VALUES(0,14,0,X'080E9A01091A070A0568656C6C6F'),(1,132,0,X'0884012A0F220D120B72756E5F636F6D6D616E64'),"
                + "(2,15,0,X'080FA201040A026F6B'),(3,15,0,X'080FA201FF'),(4,14,7,X'08');";
            _ = sql.ExecuteNonQuery();
        }

        var root = new TranscriptRoot(TranscriptProvider.Antigravity, _roots.Root);
        var corpus = new Infrastructure.FileTranscriptCorpus(new Infrastructure.TranscriptsSettings([root]), new Infrastructure.Reading.TranscriptFileReader(Redaction.Redactor.Default));
        var session = Assert.Single((await corpus.ListSessions(new SessionQuery(DateTimeOffset.MinValue), CancellationToken.None)).Value);
        var read = (await corpus.ReadSession(session.Ref, CancellationToken.None)).Value;
        Assert.Equal(1, session.HumanTurns);
        Assert.Equal("hello", read.Turns[0].Text);
        Assert.Equal("ok", read.Turns[^1].Text);
        Assert.Equal("run_command", Assert.Single(read.Turns.SelectMany(t => t.Tools)));
        Assert.Equal(2, read.SkippedLines);
        Assert.True(TranscriptProviderNames.TryParse("agy", out var provider));
        Assert.Equal(TranscriptProvider.Antigravity, provider);
    }

    [Fact]
    public async Task A_file_written_before_the_time_is_not_listed()
    {
        _ = _roots.Write("claude/projects/-a/new.jsonl", _t.AddMinutes(1), ClaudeLines.User("new", _t));
        _ = _roots.Write("claude/projects/-a/stale.jsonl", _t.AddMinutes(-1), ClaudeLines.User("stale", _t.AddMinutes(-2)));

        var listed = (await _roots.Corpus().ListSessions(new SessionQuery(_t), CancellationToken.None)).Value;

        Assert.Equal([_t.AddMinutes(1)], listed.Select(s => s.LastWrittenAt));
    }

    [Fact]
    public async Task Missing_roots_list_nothing()
    {
        var listed = await _roots.Corpus().ListSessions(new SessionQuery(DateTimeOffset.MinValue), CancellationToken.None);

        Assert.True(listed.IsSuccess);
        Assert.Empty(listed.Value);
    }

    [Fact]
    public async Task A_resume_whose_original_is_older_than_the_time_still_counts_only_its_own_prompts()
    {
        var copied = ClaudeLines.User("the original prompt", _t);
        _ = _roots.Write("claude/projects/-a/original.jsonl", _t.AddMinutes(10), copied, ClaudeLines.Assistant(_t.AddMinutes(1), "ok"));
        _ = _roots.Write("claude/projects/-a/resume.jsonl", _t.AddHours(2), copied, ClaudeLines.Assistant(_t.AddMinutes(1), "ok"), ClaudeLines.User("a new prompt", _t.AddHours(1)));

        var listed = (await _roots.Corpus().ListSessions(new SessionQuery(_t.AddHours(1)), CancellationToken.None)).Value;

        Assert.Equal(1, Assert.Single(listed).HumanTurns);
    }

    [Fact]
    public async Task The_same_prompt_at_another_time_is_not_a_copy()
    {
        _ = _roots.Write("claude/projects/-a/one.jsonl", _t.AddMinutes(10), ClaudeLines.User("continue", _t));
        _ = _roots.Write("claude/projects/-a/two.jsonl", _t.AddMinutes(20), ClaudeLines.User("continue", _t.AddMinutes(5)));

        var listed = (await _roots.Corpus().ListSessions(new SessionQuery(_t), CancellationToken.None)).Value;

        Assert.All(listed, s => Assert.Equal(1, s.HumanTurns));
    }

    [Fact]
    public async Task Extra_roots_are_read_like_the_default_ones()
    {
        var extra = Path.Combine(_roots.Root, "agent-homes", "claude-code", "projects");
        _ = _roots.Write("agent-homes/claude-code/projects/-a/s.jsonl", _t.AddMinutes(1), ClaudeLines.User("in an agent home", _t));
        var corpus = new Infrastructure.FileTranscriptCorpus(new Infrastructure.TranscriptsSettings([.. _roots.Roots, new TranscriptRoot(TranscriptProvider.ClaudeCode, extra)]), new Infrastructure.Reading.TranscriptFileReader(Redaction.Redactor.Default));

        var listed = (await corpus.ListSessions(new SessionQuery(_t), CancellationToken.None)).Value;

        Assert.Equal(1, Assert.Single(listed).HumanTurns);
    }

    [Fact]
    public async Task A_ref_of_a_deleted_file_is_not_found()
    {
        var path = _roots.Write("claude/projects/-a/gone.jsonl", _t, ClaudeLines.User("x", _t));
        var session = TranscriptRefs.ForFile(TranscriptProvider.ClaudeCode, path);
        File.Delete(path);

        var read = await _roots.Corpus().ReadSession(session, CancellationToken.None);

        Assert.Equal(TranscriptsErrors.SessionNotFound.Code, read.Error.Code);
    }

    public void Dispose() => _roots.Dispose();
}
