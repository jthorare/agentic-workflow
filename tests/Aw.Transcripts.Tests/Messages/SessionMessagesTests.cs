using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Infrastructure;
using Aw.Transcripts.Tests.Fixtures;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Transcripts.Tests.Messages;

/// <summary>Following one session's messages while its file grows (issue 5668).</summary>
[Lane(TestLane.Integration)]
public sealed class SessionMessagesTests : IDisposable
{
    private const string Session = "3970893f-0000-4000-8000-000000000001";
    private const string Claude = "claude/projects/-home-mate/" + Session + ".jsonl";
    private const string Codex = "codex/sessions/2026/12/23/rollout-2026-12-23T09-00-00-" + Session + ".jsonl";

    private static readonly DateTimeOffset _t = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private readonly TempRoots _roots = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_line_with_text_is_one_message()
    {
        _ = _roots.Write(Claude, _t,
            ClaudeLines.User("what is blocked?", _t),
            ClaudeLines.Assistant(_t.AddSeconds(1), "Looking.", "Read"),
            ClaudeLines.ToolResult(_t.AddSeconds(2), "tool output"),
            ClaudeLines.Assistant(_t.AddSeconds(3), text: null, "Bash"),
            ClaudeLines.Assistant(_t.AddSeconds(4), "Two things."),
            ClaudeLines.Queued("and now?", _t.AddSeconds(5)));

        var read = await Read(_roots.Messages(), after: null);

        Assert.Equal([(true, "what is blocked?"), (false, "Looking."), (false, "Two things."), (true, "and now?")], read.Messages.Select(static m => (m.FromHuman, m.Text)));
        Assert.Equal(_t.AddSeconds(5), read.Messages[^1].At);
        Assert.Equal((false, false), (read.Earlier, read.More));
    }

    [Fact]
    public async Task Positions_stay_the_same_while_the_file_grows_and_only_the_new_messages_come()
    {
        _ = _roots.Write(Claude, _t, ClaudeLines.User("first \u00e9\u4e2d", _t));
        var messages = _roots.Messages();
        var before = await Read(messages, after: null);
        _roots.Append(Claude, ClaudeLines.Assistant(_t.AddSeconds(1), "second") + "\n");

        var next = await Read(messages, before.Messages[^1].Seq);
        var fresh = await Read(_roots.Messages(), after: null);

        Assert.Equal(["second"], next.Messages.Select(static m => m.Text), StringComparer.Ordinal);
        Assert.Equal([before.Messages[0].Seq, next.Messages[0].Seq], fresh.Messages.Select(static m => m.Seq));
        Assert.Empty((await Read(messages, next.Messages[^1].Seq)).Messages);
    }

    [Fact]
    public async Task A_line_still_being_written_waits_for_its_end()
    {
        _ = _roots.Write(Claude, _t, ClaudeLines.User("first", _t));
        var messages = _roots.Messages();
        var line = ClaudeLines.Assistant(_t.AddSeconds(1), "second");
        _roots.Append(Claude, line[..40]);
        Assert.Equal(["first"], (await Read(messages, after: null)).Messages.Select(static m => m.Text), StringComparer.Ordinal);

        _roots.Append(Claude, line[40..] + "\n");

        Assert.Equal(["first", "second"], (await Read(messages, after: null)).Messages.Select(static m => m.Text), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_first_read_gives_the_newest_messages_and_says_that_earlier_ones_are_left_out()
    {
        _ = _roots.Write(Claude, _t, [.. Enumerable.Range(1, 60).Select(static i => ClaudeLines.Assistant(_t.AddSeconds(i), Name(i)))]);

        var read = await Read(_roots.Messages(), after: null, most: 50);

        Assert.Equal((50, Name(11), Name(60)), (read.Messages.Count, read.Messages[0].Text, read.Messages[^1].Text));
        Assert.Equal((true, false), (read.Earlier, read.More));
    }

    [Fact]
    public async Task A_caller_far_behind_reads_on_without_a_gap()
    {
        _ = _roots.Write(Claude, _t, [.. Enumerable.Range(1, 60).Select(static i => ClaudeLines.Assistant(_t.AddSeconds(i), Name(i)))]);
        var messages = _roots.Messages();

        var one = await Read(messages, after: 0, most: 50);
        var two = await Read(messages, one.Messages[^1].Seq, most: 50);

        Assert.Equal((Name(2), Name(51), true), (one.Messages[0].Text, one.Messages[^1].Text, one.More));
        Assert.Equal((Name(52), Name(60), false), (two.Messages[0].Text, two.Messages[^1].Text, two.More));
        Assert.Equal((false, false), (one.Earlier, two.Earlier));
    }

    [Fact]
    public async Task In_a_long_file_positions_are_those_of_the_whole_file_and_a_gap_is_told()
    {
        var filler = ClaudeLines.ToolResult(_t, new string('x', 1024 * 1024));
        _ = _roots.Write(Claude, _t, ClaudeLines.User("long ago", _t), filler, filler, filler, filler, filler, ClaudeLines.Assistant(_t, "newest"));
        var length = new FileInfo(Path.Combine(_roots.Root, Claude)).Length;

        var read = await Read(_roots.Messages(), after: 0);

        var only = Assert.Single(read.Messages);
        Assert.Equal("newest", only.Text);
        Assert.InRange(only.Seq, 5L * 1024 * 1024, length);
        Assert.True(read.Earlier);
    }

    // why: the end of the file is all that is held, and a chat that opens on a huge tool result looked empty (issue 6936)
    [Theory]
    [InlineData(1, 5)]
    [InlineData(6, 1)]
    public async Task A_huge_tool_result_at_the_end_does_not_hide_the_messages_before_it(int results, int megabytes)
    {
        _ = _roots.Write(Claude, _t, [ClaudeLines.User("ask", _t), ClaudeLines.Assistant(_t, "answer"), .. Enumerable.Repeat(Result(megabytes), results)]);
        var messages = _roots.Messages();

        var read = await Read(messages, after: null);

        Assert.Equal(["ask", "answer"], read.Messages.Select(static m => m.Text), StringComparer.Ordinal);
        Assert.Equal((0L, false, null, false), (read.Messages[0].Seq, read.Earlier, read.Before, read.More));
    }

    [Fact]
    public async Task Only_the_newest_messages_before_a_huge_tool_result_come_and_the_rest_is_told()
    {
        _ = _roots.Write(Claude, _t, [.. Enumerable.Range(1, 60).Select(static i => ClaudeLines.Assistant(_t.AddSeconds(i), Name(i))), Result(5)]);
        var messages = _roots.Messages();

        var read = await Read(messages, after: null);

        Assert.Equal((50, Name(11), Name(60), true), (read.Messages.Count, read.Messages[0].Text, read.Messages[^1].Text, read.Earlier));
        Assert.Equal(10, (await messages.ReadBefore(Session, read.Messages[0].Seq, most: 50, Token))?.Messages.Count);
    }

    // why: a caller that has the last message was told every second that messages were left out
    [Fact]
    public async Task A_caller_with_the_last_message_misses_nothing_when_a_huge_tool_result_comes()
    {
        _ = _roots.Write(Claude, _t, ClaudeLines.User("ask", _t), ClaudeLines.Assistant(_t, "answer"));
        var messages = _roots.Messages();
        var last = (await Read(messages, after: null)).Messages[^1].Seq;
        _roots.Append(Claude, Result(17) + "\n");

        var quiet = await Read(messages, last);
        _roots.Append(Claude, ClaudeLines.Assistant(_t, "done") + "\n");
        var next = await Read(messages, last);

        Assert.Equal((0, false), (quiet.Messages.Count, quiet.Earlier));
        Assert.Equal((false, "done"), (next.Earlier, Assert.Single(next.Messages).Text));
    }

    [Fact]
    public async Task A_huge_tool_result_still_being_written_does_not_hide_the_messages_before_it()
    {
        _ = _roots.Write(Claude, _t, ClaudeLines.User("ask", _t));
        var result = Result(6);
        _roots.Append(Claude, result[..^40]);
        var messages = _roots.Messages();
        Assert.Equal(["ask"], (await Read(messages, after: null)).Messages.Select(static m => m.Text), StringComparer.Ordinal);

        _roots.Append(Claude, result[^40..] + "\n" + ClaudeLines.Assistant(_t, "answer") + "\n");

        Assert.Equal(["ask", "answer"], (await Read(messages, after: null)).Messages.Select(static m => m.Text), StringComparer.Ordinal);
    }

    // why: a chat asks every second, so the way back is read once. The file changes behind it here to show that
    [Fact]
    public async Task The_way_back_is_read_once()
    {
        var path = _roots.Write(Claude, _t, ClaudeLines.User("ask", _t), Result(5));
        var messages = _roots.Messages();
        _ = await Read(messages, after: null);
        await using (var file = File.OpenWrite(path))
        {
            await file.WriteAsync(new byte[20], Token);
        }

        Assert.Equal("ask", Assert.Single((await Read(messages, after: null)).Messages).Text);
    }

    // why: messages found before an older end of the file would stand in front of the new one, and everything between would be missing
    [Fact]
    public async Task What_was_found_before_is_dropped_when_the_file_is_read_again_from_later_on()
    {
        _ = _roots.Write(Claude, _t, ClaudeLines.User("ask", _t), Result(5));
        var messages = _roots.Messages();
        _ = await Read(messages, after: null);

        _roots.Append(Claude, ClaudeLines.Assistant(_t, "between") + "\n" + Result(13) + "\n" + ClaudeLines.Assistant(_t, "after") + "\n");

        Assert.Equal(["after"], (await Read(messages, after: null)).Messages.Select(static m => m.Text), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_file_that_got_shorter_is_read_from_its_start()
    {
        _ = _roots.Write(Claude, _t, ClaudeLines.User("one", _t), ClaudeLines.Assistant(_t, "two"));
        var messages = _roots.Messages();
        _ = await Read(messages, after: null);
        _ = _roots.Write(Claude, _t, ClaudeLines.User("new", _t));

        Assert.Equal(["new"], (await Read(messages, after: null)).Messages.Select(static m => m.Text), StringComparer.Ordinal);
    }

    // why: Codex writes a prompt twice, and the second record takes the place of the first
    [Fact]
    public async Task A_codex_prompt_keeps_its_position_when_its_second_record_comes()
    {
        _ = _roots.Write(Codex, _t, CodexLines.Meta(_t, Session, "/home/mate"), CodexLines.UserItem(_t.AddSeconds(1), "hello"));
        var messages = _roots.Messages();
        var before = Assert.Single((await Read(messages, after: null)).Messages);
        _roots.Append(Codex, CodexLines.UserMessage(_t.AddSeconds(1), "hello") + "\n" + CodexLines.Said(_t.AddSeconds(2), "hi") + "\n");

        var all = await Read(messages, after: null);

        Assert.Equal([(true, "hello"), (false, "hi")], all.Messages.Select(static m => (m.FromHuman, m.Text)));
        Assert.Equal(before.Seq, all.Messages[0].Seq);
        Assert.Equal(["hi"], (await Read(messages, before.Seq)).Messages.Select(static m => m.Text), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("no-such-session")]
    [InlineData("000000000001")]
    [InlineData("")]
    public async Task Only_the_whole_session_id_finds_a_transcript(string session)
    {
        _ = _roots.Write(Claude, _t, ClaudeLines.User("private", _t));

        Assert.Null(await _roots.Messages().Read(session, after: null, most: 50, Token));
    }

    [Fact]
    public async Task A_session_that_starts_its_file_later_is_found_after_the_wait()
    {
        var clock = new FakeTimeProvider(_t);
        var messages = _roots.Messages(clock);
        Assert.Null(await messages.Read(Session, after: null, most: 50, Token));
        _ = _roots.Write(Claude, _t, ClaudeLines.User("hello", _t));

        Assert.Null(await messages.Read(Session, after: null, most: 50, Token));   // why: a miss is not searched again at once, a search stats every transcript
        clock.Advance(TimeSpan.FromSeconds(6));

        Assert.NotNull(await messages.Read(Session, after: null, most: 50, Token));
    }

    [Fact]
    public async Task A_secret_is_scrubbed()
    {
        const string Key = "ghp_" + "abcdefghijklmnopqrstuvwxyz0123456789";
        _ = _roots.Write(Claude, _t, ClaudeLines.Assistant(_t, "GITHUB_TOKEN=" + Key));

        Assert.DoesNotContain(Key, Assert.Single((await Read(_roots.Messages(), after: null)).Messages).Text, StringComparison.Ordinal);
    }

    public void Dispose() => _roots.Dispose();

    private static string Result(int megabytes) => ClaudeLines.ToolResult(_t, new string('x', megabytes * 1024 * 1024));

    private static string Name(int i) => "m" + i.ToString(CultureInfo.InvariantCulture);

    private static async Task<SessionMessages> Read(FileSessionMessages messages, long? after, int most = 50)
    {
        var read = await messages.Read(Session, after, most, Token);
        Assert.NotNull(read);
        return read;
    }
}
