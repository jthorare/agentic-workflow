using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Transcripts.Infrastructure;
using Aw.Transcripts.Tests.Fixtures;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Transcripts.Tests.Messages;

/// <summary>Several chats open at once: each session keeps its own place (issue 7040).</summary>
[Lane(TestLane.Integration)]
public sealed class ManySessionMessagesTests : IDisposable
{
    private const int Kept = 8;

    private static readonly DateTimeOffset _t = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private readonly TempRoots _roots = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // why: a second, newer file of the same session is what a new search would pick, so the answer tells whether there was one
    [Fact]
    public async Task Two_sessions_read_in_turn_are_each_found_once()
    {
        Start(1, "one");
        Start(2, "two");
        var messages = _roots.Messages();
        _ = await Texts(messages, 1);
        _ = await Texts(messages, 2);
        NewerCopy(1);
        NewerCopy(2);

        Assert.Equal(["one"], await Texts(messages, 1), StringComparer.Ordinal);
        Assert.Equal(["two"], await Texts(messages, 2), StringComparer.Ordinal);
    }

    // why: a reader that starts again holds only the end of a long file, so the first message tells that the place was kept
    [Fact]
    public async Task A_file_that_grows_keeps_its_place_while_another_session_is_read()
    {
        Start(1, "ask");
        Start(2, "two");
        var messages = _roots.Messages();
        _ = await Texts(messages, 1);
        _ = await Texts(messages, 2);
        _roots.Append(Claude(1), ClaudeLines.ToolResult(_t, new string('x', 5 * 1024 * 1024)) + "\n" + ClaudeLines.Assistant(_t, "done") + "\n");

        Assert.Equal(["ask", "done"], await Texts(messages, 1), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_file_that_is_replaced_is_read_from_its_start_and_the_other_stays()
    {
        _ = _roots.Write(Claude(1), _t, ClaudeLines.User("old", _t), ClaudeLines.Assistant(_t, "older answer"));
        Start(2, "two");
        var messages = _roots.Messages();
        _ = await Texts(messages, 1);
        _ = await Texts(messages, 2);
        Start(1, "new");

        Assert.Equal(["new"], await Texts(messages, 1), StringComparer.Ordinal);
        Assert.Equal(["two"], await Texts(messages, 2), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_file_that_goes_away_drops_its_own_session_only()
    {
        Start(1, "one");
        Start(2, "two");
        var messages = _roots.Messages();
        _ = await Texts(messages, 1);
        _ = await Texts(messages, 2);
        File.Delete(Path.Combine(_roots.Root, Claude(1)));
        NewerCopy(2);

        Assert.Null(await messages.Read(Id(1), after: null, most: 50, Token));
        Assert.Equal(["two"], await Texts(messages, 2), StringComparer.Ordinal);
    }

    [Fact]
    public async Task One_more_session_than_kept_drops_the_one_read_longest_ago()
    {
        var messages = _roots.Messages();
        for (var i = 1; i <= Kept; i++)
        {
            Start(i, "first");
            _ = await Texts(messages, i);
        }

        _ = await Texts(messages, 1);
        Start(Kept + 1, "first");
        _ = await Texts(messages, Kept + 1);
        NewerCopy(1);
        NewerCopy(2);

        Assert.Equal(["first"], await Texts(messages, 1), StringComparer.Ordinal);
        Assert.Equal(["newer"], await Texts(messages, 2), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Sessions_without_a_file_read_in_turn_are_not_searched_again_at_once()
    {
        var clock = new FakeTimeProvider(_t);
        var messages = _roots.Messages(clock);
        Assert.Null(await messages.Read(Id(1), after: null, most: 50, Token));
        Assert.Null(await messages.Read(Id(2), after: null, most: 50, Token));
        Start(1, "hello");

        Assert.Null(await messages.Read(Id(1), after: null, most: 50, Token));
        clock.Advance(TimeSpan.FromSeconds(6));

        Assert.Equal(["hello"], await Texts(messages, 1), StringComparer.Ordinal);
    }

    public void Dispose() => _roots.Dispose();

    private static string Id(int session) => string.Create(CultureInfo.InvariantCulture, $"3970893f-0000-4000-8000-{session:d12}");

    private static string Claude(int session) => "claude/projects/-home-acme-shop/" + Id(session) + ".jsonl";

    private void Start(int session, string said) => _ = _roots.Write(Claude(session), _t, ClaudeLines.User(said, _t));

    private void NewerCopy(int session) => _ = _roots.Write("claude/projects/-home-acme-copy/" + Id(session) + ".jsonl", _t.AddHours(1), ClaudeLines.User("newer", _t));

    private static async Task<IReadOnlyList<string>> Texts(FileSessionMessages messages, int session)
    {
        var read = await messages.Read(Id(session), after: null, most: 50, Token);
        Assert.NotNull(read);
        return [.. read.Messages.Select(static m => m.Text)];
    }
}
