using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Transcripts.Core;
using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Infrastructure;
using Aw.Transcripts.Tests.Fixtures;

namespace Aw.Transcripts.Tests.Messages;

/// <summary>Following an Antigravity conversation, a database, while the agent writes it (issue 5696).</summary>
[Lane(TestLane.Integration)]
public sealed class AntigravityMessagesTests : IDisposable
{
    private const string Session = "3970893f-0000-4000-8000-000000000001";
    private const string Child = "3970893f-0000-4000-8000-000000000002";

    private static readonly DateTimeOffset _t = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private readonly TempRoots _roots = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Antigravity_conversation_shows_both_sides_in_order()
    {
        AntigravitySteps.Write(_roots, Session, folder: null, AntigravitySteps.User("what is blocked?", _t), AntigravitySteps.Said("Looking.", _t.AddSeconds(1)),
            AntigravitySteps.Call("view_file", _t.AddSeconds(2)), AntigravitySteps.Said("", _t.AddSeconds(3)), AntigravitySteps.Said("Two things.", _t.AddSeconds(4)));

        var read = await Read(_roots.Messages(), after: null);

        Assert.Equal([(1L, true, "what is blocked?"), (2L, false, "Looking."), (5L, false, "Two things.")], read.Messages.Select(static m => (m.Seq, m.FromHuman, m.Text)));
        Assert.Equal(_t.AddSeconds(4), read.Messages[^1].At);
        Assert.Equal((false, false, TranscriptProvider.Antigravity), (read.Earlier, read.More, read.Provider));
    }

    [Fact]
    public async Task Antigravity_follow_picks_up_appended_steps_without_duplicates()
    {
        AntigravitySteps.Write(_roots, Session, folder: null, AntigravitySteps.User("first", _t));
        await using var live = AntigravitySteps.Live(_roots, Session);
        var messages = _roots.Messages();
        var last = (await Read(messages, after: null)).Messages[^1].Seq;
        Assert.Empty((await Read(messages, last)).Messages);

        AntigravitySteps.Add(live, 1, AntigravitySteps.Said("second", _t.AddSeconds(1)));
        AntigravitySteps.Add(live, 2, AntigravitySteps.Said("third", _t.AddSeconds(2)));

        Assert.Equal(["second", "third"], Texts(await Read(messages, last)), StringComparer.Ordinal);
        Assert.Equal(["first", "second", "third"], Texts(await Read(messages, after: null)), StringComparer.Ordinal);
        Assert.Empty((await Read(messages, after: 3)).Messages);
    }

    // why: a message never grows for a caller that has it, so half of a reply would stay half
    [Fact]
    public async Task Antigravity_reply_still_being_written_waits_for_its_end()
    {
        AntigravitySteps.Write(_roots, Session, folder: null, AntigravitySteps.User("ask", _t));
        await using var live = AntigravitySteps.Live(_roots, Session);
        var messages = _roots.Messages();
        AntigravitySteps.Add(live, 1, AntigravitySteps.Said("hal", _t), status: 8);
        Assert.Empty((await Read(messages, after: 1)).Messages);

        AntigravitySteps.Add(live, 1, AntigravitySteps.Said("half and whole", _t));

        Assert.Equal(["half and whole"], Texts(await Read(messages, after: 1)), StringComparer.Ordinal);
    }

    // why: a person can type the next prompt while the agent still writes, and the half reply before it would stay half
    [Fact]
    public async Task Antigravity_queued_prompt_does_not_show_the_reply_before_it_too_early()
    {
        AntigravitySteps.Write(_roots, Session, folder: null, AntigravitySteps.User("ask", _t));
        await using var live = AntigravitySteps.Live(_roots, Session);
        var messages = _roots.Messages();
        AntigravitySteps.Add(live, 1, AntigravitySteps.Said("hal", _t), status: 8);
        AntigravitySteps.Add(live, 2, AntigravitySteps.User("and then", _t), status: 11);
        Assert.Empty((await Read(messages, after: 1)).Messages);

        AntigravitySteps.Add(live, 1, AntigravitySteps.Said("half and whole", _t));
        AntigravitySteps.Add(live, 2, AntigravitySteps.User("and then", _t));

        Assert.Equal(["half and whole", "and then"], Texts(await Read(messages, after: 1)), StringComparer.Ordinal);
    }

    // why: an agent that was killed leaves such a step behind, and it must not hide the rest for ever
    [Fact]
    public async Task Antigravity_unfinished_reply_shows_once_the_conversation_went_on()
    {
        AntigravitySteps.Write(_roots, Session, folder: null, AntigravitySteps.User("ask", _t));
        await using var live = AntigravitySteps.Live(_roots, Session);
        AntigravitySteps.Add(live, 1, AntigravitySteps.Said("cut off", _t), status: 8);
        AntigravitySteps.Add(live, 2, AntigravitySteps.User("go on", _t));

        Assert.Equal(["ask", "cut off", "go on"], Texts(await Read(_roots.Messages(), after: null)), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Antigravity_newest_messages_come_first_and_a_caller_far_behind_reads_on_without_a_gap()
    {
        Sixty();
        var messages = _roots.Messages();

        var newest = await Read(messages, after: null);
        var one = await Read(messages, after: 1);
        var two = await Read(messages, one.Messages[^1].Seq);

        Assert.Equal((50, "m11", "m60", true, false), (newest.Messages.Count, newest.Messages[0].Text, newest.Messages[^1].Text, newest.Earlier, newest.More));
        Assert.Equal(("m2", "m51", false, true), (one.Messages[0].Text, one.Messages[^1].Text, one.Earlier, one.More));
        Assert.Equal(("m52", "m60", false, false), (two.Messages[0].Text, two.Messages[^1].Text, two.Earlier, two.More));
    }

    [Fact]
    public async Task Antigravity_page_before_returns_earlier_messages_and_earlier_flag()
    {
        Sixty();
        var messages = _roots.Messages();

        var one = await messages.ReadBefore(Session, before: 60, most: 50, Token);
        Assert.NotNull(one);
        var two = await messages.ReadBefore(Session, one.Before ?? -1, most: 50, Token);
        Assert.NotNull(two);

        Assert.Equal(("m10", "m59", true, false, 10L), (one.Messages[0].Text, one.Messages[^1].Text, one.Earlier, one.More, one.Before));
        Assert.Equal((9, "m1", "m9", false, false, null), (two.Messages.Count, two.Messages[0].Text, two.Messages[^1].Text, two.Earlier, two.More, two.Before));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(62)]
    public async Task Antigravity_place_outside_the_conversation_is_refused(long before)
    {
        Sixty();

        Assert.NotNull(await _roots.Messages().ReadBefore(Session, before: 61, most: 50, Token));
        Assert.Null(await _roots.Messages().ReadBefore(Session, before, most: 50, Token));
    }

    [Fact]
    public async Task Antigravity_subagent_and_machine_prompts_are_not_shown_as_human_chat()
    {
        AntigravitySteps.Write(_roots, Session, folder: null, AntigravitySteps.User("<system-reminder>be good</system-reminder>", _t), AntigravitySteps.Said("ok", _t));
        AntigravitySteps.Write(_roots, Child, folder: null, AntigravitySteps.User("a task from the parent", _t), AntigravitySteps.Said("done", _t));
        AntigravitySteps.Summarize(_roots, Child, "/repo", parent: Session);
        var messages = _roots.Messages();

        Assert.Equal([(false, "ok")], (await Read(messages, after: null)).Messages.Select(static m => (m.FromHuman, m.Text)));
        Assert.Null(await messages.Read(Child, after: null, most: 50, Token));
        Assert.Null(await messages.ReadBefore(Child, before: 2, most: 50, Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("000000000001")]
    [InlineData("3970893f000040008000000000000001")]
    [InlineData("3970893f-0000-4000-8000-000000000009")]
    [InlineData("../conversations/" + Session)]
    public async Task Antigravity_unknown_or_non_guid_session_id_returns_null(string session)
    {
        AntigravitySteps.Write(_roots, Session, folder: null, AntigravitySteps.User("ask", _t));

        Assert.NotNull(await _roots.Messages().Read(Session, after: null, most: 50, Token));
        Assert.Null(await _roots.Messages().Read(session, after: null, most: 50, Token));
    }

    [Fact]
    public async Task Antigravity_secret_is_scrubbed()
    {
        var made = "ghp_" + new string('a', 36);
        AntigravitySteps.Write(_roots, Session, folder: null, AntigravitySteps.Said("key " + made, _t));

        Assert.DoesNotContain(made, Assert.Single((await Read(_roots.Messages(), after: null)).Messages).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Antigravity_file_that_is_no_database_gives_null()
    {
        _ = _roots.Write("antigravity/conversations/" + Session + ".db", _t, "not a database");

        Assert.Null(await _roots.Messages().Read(Session, after: null, most: 50, Token));
    }

    [Fact]
    public async Task Antigravity_late_subagent_summary_hides_cached_conversation()
    {
        AntigravitySteps.Write(_roots, Child, folder: null, AntigravitySteps.User("a task from the parent", _t), AntigravitySteps.Said("done", _t));
        var messages = _roots.Messages();
        Assert.NotNull(await messages.Read(Child, after: null, most: 50, Token));

        AntigravitySteps.Summarize(_roots, Child, "/repo", parent: Session);

        Assert.Null(await messages.Read(Child, after: null, most: 50, Token));
    }

    [Fact]
    public async Task Antigravity_overflow_step_index_does_not_crash_or_wrap_seq()
    {
        AntigravitySteps.Write(_roots, Session, folder: null, AntigravitySteps.User("first", _t));
        await using var live = AntigravitySteps.Live(_roots, Session);
        AntigravitySteps.Add(live, int.MaxValue, AntigravitySteps.Said("at max", _t.AddSeconds(1)));
        AntigravitySteps.Add(live, (long)int.MaxValue + 10, AntigravitySteps.Said("past max", _t.AddSeconds(2)));
        var messages = _roots.Messages();

        Assert.Equal([(1L, "first")], (await Read(messages, after: null)).Messages.Select(static m => (m.Seq, m.Text)));
        Assert.Equal([(1L, "first")], (await messages.ReadBefore(Session, before: 2, most: 50, Token))?.Messages.Select(static m => (m.Seq, m.Text)));
        Assert.Null(await messages.ReadBefore(Session, before: (long)int.MaxValue + 100, most: 50, Token));
    }

    [Fact]
    public async Task Antigravity_empty_steps_table_returns_no_messages()
    {
        AntigravitySteps.Write(_roots, Session, folder: null);

        var read = await Read(_roots.Messages(), after: null);

        Assert.Empty(read.Messages);
        Assert.Equal((false, false), (read.Earlier, read.More));
    }

    public void Dispose() => _roots.Dispose();

    private void Sixty() =>
        AntigravitySteps.Write(_roots, Session, folder: null, [.. Enumerable.Range(1, 60).Select(static i => AntigravitySteps.Said("m" + i.ToString(CultureInfo.InvariantCulture), _t.AddSeconds(i)))]);

    private static IEnumerable<string> Texts(SessionMessages read) => read.Messages.Select(static m => m.Text);

    private static async Task<SessionMessages> Read(FileSessionMessages messages, long? after)
    {
        var read = await messages.Read(Session, after, most: 50, Token);
        Assert.NotNull(read);
        return read;
    }
}
