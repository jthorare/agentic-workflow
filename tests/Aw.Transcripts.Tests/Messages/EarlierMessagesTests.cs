using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Transcripts.Core;
using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Infrastructure;
using Aw.Transcripts.Infrastructure.Files;
using Aw.Transcripts.Infrastructure.Reading;
using Aw.Transcripts.Tests.Fixtures;

namespace Aw.Transcripts.Tests.Messages;

/// <summary>Reading the messages before a place, from the file's end towards its start (issue 6039).</summary>
[Lane(TestLane.Integration)]
public sealed class EarlierMessagesTests : IDisposable
{
    private const string Session = "3970893f-0000-4000-8000-000000000001";
    private const string Claude = "claude/projects/-home-mate/" + Session + ".jsonl";
    private const string Codex = "codex/sessions/2026/12/23/rollout-2026-12-23T09-00-00-" + Session + ".jsonl";

    private static readonly DateTimeOffset _t = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private readonly TempRoots _roots = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_step_gives_the_messages_before_the_last_one_until_the_start()
    {
        _ = _roots.Write(Claude, _t, Said(120));
        var messages = _roots.Messages();
        var newest = await Newest(messages);

        var one = await Older(messages, newest.Messages[0].Seq);
        var two = await Older(messages, Assert.NotNull(one.Before));

        Assert.Equal((Name(21), Name(70), true, one.Messages[0].Seq), (one.Messages[0].Text, one.Messages[^1].Text, one.Earlier, one.Before));
        Assert.Equal((20, Name(1), Name(20)), (two.Messages.Count, two.Messages[0].Text, two.Messages[^1].Text));
        Assert.Equal((false, null, false), (two.Earlier, two.Before, two.More));
    }

    [Fact]
    public async Task Before_the_very_start_there_is_nothing()
    {
        _ = _roots.Write(Claude, _t, Said(2));
        var messages = _roots.Messages();
        var first = (await Newest(messages)).Messages[0].Seq;

        var older = await Older(messages, first);

        Assert.Equal((0, 0, false, null), (first, older.Messages.Count, older.Earlier, older.Before));
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(5L)]
    [InlineData(1_000_000L)]
    [InlineData(long.MaxValue)]
    public async Task A_place_that_is_not_the_start_of_a_line_is_refused(long place)
    {
        _ = _roots.Write(Claude, _t, Said(2));

        Assert.Null(await _roots.Messages().ReadBefore(Session, place, most: 50, Token));
    }

    [Fact]
    public async Task The_end_of_the_file_and_a_line_still_being_written_are_no_places()
    {
        _ = _roots.Write(Claude, _t, Said(2));
        var end = new FileInfo(Path.Combine(_roots.Root, Claude)).Length;
        var messages = _roots.Messages();
        Assert.Null(await messages.ReadBefore(Session, end, most: 50, Token));
        _roots.Append(Claude, ClaudeLines.Assistant(_t, "half")[..30]);

        Assert.Null(await messages.ReadBefore(Session, end, most: 50, Token));
        var second = (await Newest(messages)).Messages[1].Seq;
        Assert.Equal([Name(1)], (await Older(messages, second)).Messages.Select(static m => m.Text), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_place_from_before_the_file_was_replaced_is_refused()
    {
        _ = _roots.Write(Claude, _t, Said(3));
        var messages = _roots.Messages();
        var place = (await Newest(messages)).Messages[2].Seq;
        _ = _roots.Write(Claude, _t, ClaudeLines.Assistant(_t, new string('x', 3000)), ClaudeLines.Assistant(_t, "after"));

        Assert.Null(await messages.ReadBefore(Session, place, most: 50, Token));
    }

    [Fact]
    public async Task Another_session_has_no_places()
    {
        _ = _roots.Write(Claude, _t, Said(2));

        Assert.Null(await _roots.Messages().ReadBefore("no-such-session", 0, most: 50, Token));
    }

    [Fact]
    public async Task Windows_line_ends_are_read()
    {
        _ = _roots.Write(Claude, _t, string.Join("\r\n", Said(3)) + "\r");
        var messages = _roots.Messages();
        var last = (await Newest(messages)).Messages[2].Seq;

        Assert.Equal([Name(1), Name(2)], (await Older(messages, last)).Messages.Select(static m => m.Text), StringComparer.Ordinal);
    }

    // why: Codex writes a prompt twice; a step or a window that cuts between the two must not show it twice
    [Theory]
    [InlineData(1, 100_000)]
    [InlineData(2, 100_000)]
    [InlineData(3, 100_000)]
    [InlineData(50, 1200)]
    [InlineData(50, 1500)]
    [InlineData(50, 2000)]
    public async Task Codex_messages_come_once_each(int most, int budget)
    {
        string[] lines =
        [
            CodexLines.Meta(_t, Session, "/home/mate"),
            .. Enumerable.Range(1, 6).SelectMany(i => new[] { CodexLines.UserItem(_t.AddSeconds(i), "ask " + Name(i)), CodexLines.UserMessage(_t.AddSeconds(i), "ask " + Name(i)), CodexLines.Said(_t.AddSeconds(i), Name(i)) }),
        ];
        _ = _roots.Write(Codex, _t, lines);
        var all = (await Newest(_roots.Messages())).Messages;

        List<SessionMessage> walked = [all[^1]];
        for (long? place = all[^1].Seq; place is { } at;)
        {
            var older = await Walk(at, most, block: 400, budget, TranscriptProvider.Codex);
            walked.InsertRange(0, older.Messages);
            place = older.Before;
        }

        Assert.Equal(all.Select(static m => (m.Seq, m.Text)), walked.Select(static m => (m.Seq, m.Text)));
    }

    // why: a block of 16 bytes has edges inside letters of two, three and four bytes and inside every line
    [Fact]
    public async Task Letters_of_several_bytes_and_lines_longer_than_a_block_stay_whole()
    {
        const string Words = "\u00e9\u4e2d\U0001F600 \u00e9\u4e2d\U0001F600 \u00e9\u4e2d\U0001F600";
        _ = _roots.Write(Claude, _t, [.. Enumerable.Range(1, 5).Select(i => ClaudeLines.Assistant(_t, new string('a', i) + Words))]);
        var last = (await Newest(_roots.Messages())).Messages[4].Seq;

        var read = await Walk(last, most: 50, block: 16, budget: 1024 * 1024);

        Assert.Equal(Enumerable.Range(1, 4).Select(i => new string('a', i) + Words), read.Messages.Select(static m => m.Text), StringComparer.Ordinal);
    }

    // why: a huge tool result fills the window; the answer has to move back anyway, or the same place is asked for ever
    [Theory]
    [InlineData(600)]
    [InlineData(2048)]
    public async Task A_window_without_messages_still_moves_back(int budget)
    {
        _ = _roots.Write(Claude, _t,
            ClaudeLines.Assistant(_t, "first"), ClaudeLines.ToolResult(_t, new string('x', 5000)), ClaudeLines.ToolResult(_t, "small"),
            ClaudeLines.ToolResult(_t, "small"), ClaudeLines.Assistant(_t, "last"));
        var place = (await Newest(_roots.Messages())).Messages[1].Seq;

        List<string> seen = [];
        List<long> places = [place];
        for (long? next = place; next is { } at;)
        {
            var older = await Walk(at, most: 50, block: 64, budget: budget);
            seen.InsertRange(0, older.Messages.Select(static m => m.Text));
            Assert.True(older.Before is null || older.Before < at);
            Assert.Equal(older.Before is not null, older.Earlier);
            next = older.Before;
            Assert.True(places.Count < 100);
            places.Add(at);
        }

        Assert.Equal(["first"], seen, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_long_conversation_is_not_read_whole()
    {
        var path = _roots.Write(Claude, _t, [.. Said(100), ClaudeLines.ToolResult(_t, new string('x', 6 * 1024 * 1024)), .. Said(100)]);
        var last = (await Newest(_roots.Messages())).Messages[^1].Seq;
        await using var stream = new CountingStream(path);

        var read = await EarlierMessages.Read(new(stream, last, Most: 50, static () => Lines(TranscriptProvider.ClaudeCode)), Token);

        Assert.Equal(50, read?.Messages.Count);
        Assert.InRange(stream.BytesRead, 1, 256 * 1024);
    }

    // why: the search for a message has an end, and the caller can go on from there (issue 6936)
    [Theory]
    [InlineData(1, 0)]
    [InlineData(16, 1)]
    public async Task A_search_that_finds_no_message_gives_the_place_to_go_on_from(int windows, int found)
    {
        var (_, file) = await Quiet(windows);

        var read = await file.Page(after: null, most: 50, Token);

        Assert.NotNull(read);
        Assert.Equal((found, found == 0, found == 0), (read.Messages.Count, read.Earlier, read.Before is not null));
    }

    [Fact]
    public async Task From_the_place_of_a_search_that_found_nothing_the_way_goes_on_to_the_first_message()
    {
        var (_, file) = await Quiet();
        var read = await file.Page(after: null, most: 50, Token);

        List<string> seen = [];
        while (read?.Before is { } place)
        {
            read = await file.PageBefore(place, most: 50, Token);
            Assert.NotNull(read);
            Assert.True(read.Before is null || read.Before < place);
            seen.InsertRange(0, read.Messages.Select(static m => m.Text));
        }

        Assert.Equal(["first"], seen, StringComparer.Ordinal);
    }

    // why: a chat asks every second, and this search is the longest one. The file changes behind it here to show that it isn't read again
    [Fact]
    public async Task A_search_that_found_nothing_is_not_done_again()
    {
        var (path, file) = await Quiet();
        var first = await file.Page(after: null, most: 50, Token);
        _ = Assert.NotNull(first?.Before);
        await File.WriteAllBytesAsync(path, new byte[new FileInfo(path).Length], Token);

        Assert.Equal(first.Before, (await file.Page(after: null, most: 50, Token))?.Before);
    }

    public void Dispose() => _roots.Dispose();

    // one message, then 12 MB without any: more than what is held and one window
    private async Task<(string Path, FollowedFile File)> Quiet(int windows = 1)
    {
        var path = _roots.Write(Claude, _t, [ClaudeLines.Assistant(_t, "first"), .. Enumerable.Repeat(ClaudeLines.ToolResult(_t, new string('x', 1024 * 1024)), 12)]);
        var file = new FollowedFile(new TranscriptFile(TranscriptProvider.ClaudeCode, path, _t, ParentPath: null), new TranscriptFileReader(Redactor.Default), windows);
        Assert.True(await file.Follow(Token));
        return (path, file);
    }

    private static string Name(int i) => "m" + i.ToString(CultureInfo.InvariantCulture);

    private static string[] Said(int count) => [.. Enumerable.Range(1, count).Select(static i => ClaudeLines.Assistant(_t.AddSeconds(i), Name(i)))];

    private static ILineReader Lines(TranscriptProvider provider) => new TranscriptFileReader(Redactor.Default).LineReader(new TranscriptFile(provider, "s.jsonl", _t, ParentPath: null));

    private async Task<SessionMessages> Walk(long before, int most, int block, int budget, TranscriptProvider provider = TranscriptProvider.ClaudeCode)
    {
        await using var stream = File.OpenRead(Path.Combine(_roots.Root, provider == TranscriptProvider.Codex ? Codex : Claude));
        var read = await EarlierMessages.Read(new(stream, before, most, () => Lines(provider), block, budget), Token);
        Assert.NotNull(read);
        return read;
    }

    private static async Task<SessionMessages> Newest(FileSessionMessages messages)
    {
        var read = await messages.Read(Session, after: null, most: 50, Token);
        Assert.NotNull(read);
        return read;
    }

    private static async Task<SessionMessages> Older(FileSessionMessages messages, long before, int most = 50)
    {
        var read = await messages.ReadBefore(Session, before, most, Token);
        Assert.NotNull(read);
        return read;
    }

    // why: a derived FileStream sends every asynchronous read through this one overload
    private sealed class CountingStream(string path) : FileStream(path, FileMode.Open, FileAccess.Read)
    {
        public long BytesRead { get; private set; }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
#pragma warning disable CA1835 // why: the memory overload of the base comes back to this one, so it would call itself
            var read = await base.ReadAsync(buffer, offset, count, cancellationToken);
#pragma warning restore CA1835
            BytesRead += read;
            return read;
        }
    }
}
