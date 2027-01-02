using System.Globalization;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Boards.WipQueue;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards.WipQueue;

/// <summary>The limit on agents of board cards over the real views: cards that enter at once start in order, a few at a time.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentWipLimiterTests : IDisposable
{
    private static readonly BoardId _board = BoardCardsHarness.Work;
    private static readonly BoardId _other = BoardCardsHarness.Bugs;

    private readonly ViewsHarness _views = new();
    private readonly FakeLaunchFiles _files = new();
    private readonly CardAgentIndex _index = new();
    private readonly NoWakes _wakes = new();
    private readonly FakeHostLoad _load = new();
    private AgentWipQueue _queue;

    public AgentWipLimiterTests()
    {
        _queue = new AgentWipQueue(_views.Slice.Clock);
    }

    public void Dispose() => _queue.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private AgentWipLimiter Limiter => new(_queue, new RunningCardAgents(_views.Views, _index, _files, _wakes, _views.Slice.Clock), _views.Slice.Profiles, _views.Views, _load);

    private async Task Start(int? limit, int cards = 5, int? boardLimit = null)
    {
        Profile(limit);
        await _views.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo", "Build", "Done"], Repo: null));
        await _views.Fold(EventTypes.BoardCreated, new BoardCreated(_other, "Bugs", ["Todo", "Build", "Done"], Repo: null));
        if (boardLimit is not null)
        {
            await _views.Fold(EventTypes.BoardSettingsUpdated, new BoardSettingsUpdated(_board, AutoMove: false) { MaxConcurrentAgents = boardLimit });
        }

        for (var i = 1; i <= cards; i++)
        {
            await Card(i, _board);
        }
    }

    private Task Card(int number, BoardId board) =>
        _views.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(Id(number), board, "Build", string.Create(CultureInfo.InvariantCulture, $"Card {number}"), IssueKey: null, PrimaryPr: null));

    private void Profile(int? limit, int? open = null)
    {
        var profile = new SindriProfile(1, "thor", Boards: new BoardSettings { MaxConcurrentAgents = limit, MaxOpenAgents = open });
        _views.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
    }

    private static BoardCardId Id(int number) => BoardCardId.From(string.Create(CultureInfo.InvariantCulture, $"crd-{number}"));

    private static LaunchId Launch(int number) => LaunchId.From($"LCH-{number:x32}");

    private async Task<BoardCardRow> Row(int number) => (await _views.Views.Get<BoardCardRow>(ViewNames.BoardCards, Id(number).Value, Token)).Value!;

    // why: one reading of the agents serves a second, so each question here comes a second after the last
    private async Task<bool> Enter(int number, DateTimeOffset? since = null)
    {
        Later(1);
        return (await Limiter.Enter(await Row(number), since, Token)).Value;
    }

    private async Task<string?> Line(int number) => _queue.Place(Id(number), (await Row(number)).Column)?.Line;

    // a card that got its slot: its launch is linked, asked for and started
    private async Task Run(int number, bool started = true)
    {
        var claude = AgentId.From("claude-code");
        await _views.Fold(EventTypes.BoardCardLinked, new BoardCardLinked(Id(number), BoardCardLinkKind.Session, $"claude-code/snd-{Launch(number).Value}", From: null));
        await _views.Fold(EventTypes.ItemOpenRequested, new ItemOpenRequested(Launch(number), A.FirstItemId, LaunchMode.Open, claude, "default"), A.FirstItemId);
        if (started)
        {
            await _views.Fold(EventTypes.LaunchStarted, LaunchStartedOf(number, claude), A.FirstItemId);
        }

        _ = _files.Reporting.Add(Launch(number));
    }

    private static LaunchStarted LaunchStartedOf(int number, AgentId agent) =>
        new(Launch(number), A.FirstItemId, LaunchMode.Open, agent, SessionId.From(string.Create(CultureInfo.InvariantCulture, $"session-{number}")), "tab", new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:" + new string('a', 64));

    private void Later(int seconds) => _views.Slice.Clock.Advance(TimeSpan.FromSeconds(seconds));

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public async Task Without_a_limit_every_card_starts_at_once(int? limit)
    {
        await Start(limit);

        for (var i = 1; i <= 5; i++)
        {
            Assert.True(await Enter(i));
            Assert.Null(await Line(i));
        }
    }

    [Fact]
    public async Task Cards_over_the_limit_wait_and_say_their_place()
    {
        await Start(limit: 2);

        List<bool> entered = [];
        for (var i = 1; i <= 5; i++)
        {
            entered.Add(await Enter(i));
            Later(1);
        }

        Assert.Equal([true, true, false, false, false], entered);
        Assert.Equal([null, null, "Queued (slot 1 of 3)", "Queued (slot 2 of 3)", "Queued (slot 3 of 3)"], [await Line(1), await Line(2), await Line(3), await Line(4), await Line(5)]);
    }

    [Fact]
    public async Task Cards_that_ask_at_the_same_moment_never_take_the_same_slot()
    {
        await Start(limit: 2);
        var rows = await Task.WhenAll(Enumerable.Range(1, 5).Select(Row));

        var entered = await Task.WhenAll(rows.Select(r => Limiter.Enter(r, since: null, Token).AsTask()));

        Assert.Equal(2, entered.Count(static e => e.Value));
    }

    [Theory]
    [InlineData("ended")]
    [InlineData("idle")]
    [InlineData("done")]
    public async Task A_slot_that_becomes_free_goes_to_the_card_that_waits_longest(string how)
    {
        await Start(limit: 1, cards: 3);
        Assert.True(await Enter(1));
        await Run(1);
        Later(1);
        Assert.False(await Enter(2));
        Later(1);
        Assert.False(await Enter(3));

        switch (how)
        {
            case "ended": await _views.Fold(EventTypes.SessionEnded, new SessionEnded(Launch(1), SessionEndReason.Exit, ExitCode: 0), A.FirstItemId); break;
            case "idle": _files.EndTurn(Launch(1), _views.Slice.Clock.GetUtcNow()); break;
            default: await _views.Fold(EventTypes.BoardCardMoved, new BoardCardMoved(Id(1), "Done", Version: 2)); break;
        }

        // the pass may ask for the later card first
        Assert.False(await Enter(3));
        Assert.True(await Enter(2));
        Assert.False(await Enter(3));
        Assert.Equal("Queued (slot 1 of 1)", await Line(3));
    }

    [Fact]
    public async Task An_idle_agent_whose_own_work_still_runs_keeps_its_slot()
    {
        await Start(limit: 1, cards: 2);
        Assert.True(await Enter(1));
        await Run(1);
        _files.EndTurn(Launch(1), _views.Slice.Clock.GetUtcNow());
        _files.Wait(Launch(1), _views.Slice.Clock.GetUtcNow());
        _files.SetBackgroundRunning(Launch(1), running: true);

        Assert.False(await Enter(2));
    }

    // why: an agent that opened its pull request leaves a watch on the checks running for hours (#7566)
    [Fact]
    public async Task An_agent_that_only_waits_for_a_watch_gives_its_slot_up_after_ten_minutes()
    {
        await Start(limit: 1, cards: 2);
        Assert.True(await Enter(1));
        await Run(1);
        _files.EndTurn(Launch(1), _views.Slice.Clock.GetUtcNow());
        _files.Wait(Launch(1), _views.Slice.Clock.GetUtcNow());
        _files.SetBackgroundRunning(Launch(1), running: true);

        Later(590);
        Assert.False(await Enter(2));
        Later(10);
        Assert.True(await Enter(2));
    }

    [Fact]
    public async Task Idle_sessions_take_no_slot_and_count_for_the_limit_on_open_ones()
    {
        await Start(limit: 1, cards: 4);
        Profile(limit: 1, open: 2);
        Assert.True(await Enter(1));
        await Run(1);
        _files.EndTurn(Launch(1), _views.Slice.Clock.GetUtcNow());
        Assert.True(await Enter(2));
        await Run(2);
        _files.EndTurn(Launch(2), _views.Slice.Clock.GetUtcNow());

        Assert.False(await Enter(3));
        Assert.Equal("Queued (slot 1 of 1)", await Line(3));

        await _views.Fold(EventTypes.SessionEnded, new SessionEnded(Launch(1), SessionEndReason.Exit, ExitCode: 0), A.FirstItemId);
        Assert.True(await Enter(3));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(5)]
    public async Task A_busy_computer_holds_the_cards_and_then_starts_them_a_minute_apart(int? limit)
    {
        await Start(limit, cards: 3);
        _load.Load = new HostLoad(FreeMemory: 1024L * 1024 * 1024);
        Assert.False(await Enter(1));
        Assert.False(await Enter(2));
        Assert.Equal("Waits for memory: 1 GB available, 2 GB needed (slot 2 of 2)", await Line(2));

        _load.Load = new HostLoad();
        Assert.False(await Enter(2));   // not before the older one
        Assert.False(await Enter(3));   // nor a card that comes now
        Assert.True(await Enter(1));
        Assert.False(await Enter(2));
        Assert.Equal("Waits for the agents that start before it (slot 1 of 2)", await Line(2));

        for (var i = 0; i < 4; i++)
        {
            Later(14);
            _ = await Enter(3);
        }

        Assert.True(await Enter(2));
    }

    // why: a resumed agent reports an ended turn before its line is typed, and it works right after
    [Fact]
    public async Task An_idle_agent_with_a_message_on_its_way_keeps_its_slot()
    {
        await Start(limit: 1, cards: 2);
        Assert.True(await Enter(1));
        await Run(1);
        _files.EndTurn(Launch(1), _views.Slice.Clock.GetUtcNow());
        _wakes.Waiting.Add(new CardWake(Id(1), "r1", "h", "/review", CardWakeState.Waiting) { Launch = Launch(1).Value });

        Assert.False(await Enter(2));

        _wakes.Waiting.Clear();
        Assert.True(await Enter(2));
    }

    // why: a finished column can have a skill of its own, such as harvest-workflow on Done
    [Fact]
    public async Task An_agent_that_a_finished_columns_skill_asked_for_takes_a_slot()
    {
        await Start(limit: 1, cards: 3);
        for (var i = 1; i <= 3; i++)
        {
            await _views.Fold(EventTypes.BoardCardMoved, new BoardCardMoved(Id(i), "Done", Version: 2));
        }

        Assert.True(await Enter(1));
        await Run(1);
        Later(1);

        Assert.False(await Enter(2));
        Assert.False(await Enter(3));

        _files.EndTurn(Launch(1), _views.Slice.Clock.GetUtcNow());
        Assert.True(await Enter(2));
    }

    // why: the last column of a board without 'Done' can have a skill of its own
    [Fact]
    public async Task An_agent_in_the_last_column_of_a_board_takes_a_slot_unless_the_column_is_named_as_finished()
    {
        await Start(limit: 1, cards: 0);
        var review = BoardId.From("brd-review");
        await _views.Fold(EventTypes.BoardCreated, new BoardCreated(review, "Review", ["Todo", "Build"], Repo: null));
        await Card(1, review);
        await Card(2, review);
        Assert.True(await Enter(1));
        await Run(1);

        Assert.False(await Enter(2));
    }

    [Fact]
    public async Task A_launch_that_is_asked_for_and_not_started_yet_takes_a_slot()
    {
        await Start(limit: 1, cards: 2);
        Assert.True(await Enter(1));
        await Run(1, started: false);

        Assert.False(await Enter(2));
    }

    [Fact]
    public async Task A_start_that_came_to_nothing_gives_its_slot_back()
    {
        await Start(limit: 1, cards: 2);
        Assert.True(await Enter(1));
        Assert.False(await Enter(2));

        Limiter.Back(Id(1));

        Assert.True(await Enter(2));
    }

    [Fact]
    public async Task A_slot_whose_launch_never_shows_is_free_after_a_while()
    {
        await Start(limit: 1, cards: 2);
        Assert.True(await Enter(1));
        Later(61);

        Assert.True(await Enter(2));
    }

    [Fact]
    public async Task A_card_that_stopped_asking_holds_nobody_back()
    {
        await Start(limit: 1, cards: 3);
        Assert.True(await Enter(1));
        await Run(1);
        Assert.False(await Enter(2));
        Later(21);
        Assert.False(await Enter(3));
        _files.EndTurn(Launch(1), _views.Slice.Clock.GetUtcNow());

        Assert.True(await Enter(3));
    }

    [Fact]
    public async Task A_card_that_left_the_column_is_no_longer_shown_as_queued()
    {
        await Start(limit: 1, cards: 2);
        Assert.True(await Enter(1));
        Assert.False(await Enter(2));

        await _views.Fold(EventTypes.BoardCardMoved, new BoardCardMoved(Id(2), "Todo", Version: 2));

        Assert.Null(await Line(2));
    }

    [Fact]
    public async Task After_a_restart_the_time_the_line_was_kept_still_orders_the_queue()
    {
        await Start(limit: 1, cards: 3);
        await Run(1);
        var now = _views.Slice.Clock.GetUtcNow();
        _queue.Dispose();
        _queue = new AgentWipQueue(_views.Slice.Clock);

        Assert.False(await Enter(3, now.AddSeconds(-5)));
        Assert.False(await Enter(2, now.AddSeconds(-10)));

        Assert.Equal(("Queued (slot 1 of 2)", "Queued (slot 2 of 2)"), (await Line(2), await Line(3)));
    }

    [Fact]
    public async Task A_boards_own_limit_holds_its_cards_and_leaves_other_boards_alone()
    {
        await Start(limit: null, cards: 2, boardLimit: 1);
        await Card(3, _other);

        Assert.True(await Enter(1));
        Assert.False(await Enter(2));
        Assert.True(await Enter(3));
        Assert.Equal("Queued (slot 1 of 1)", await Line(2));
    }

    [Fact]
    public async Task A_limit_taken_away_starts_the_waiting_cards()
    {
        await Start(limit: 1, cards: 2);
        Assert.True(await Enter(1));
        Assert.False(await Enter(2));

        Profile(limit: null);

        Assert.True(await Enter(2));
        Assert.Null(await Line(2));
    }

    // why: the delivery pass asks for every waiting card every 2 seconds
    [Fact]
    public async Task Forty_waiting_cards_list_each_view_once_while_nothing_changed()
    {
        await Start(limit: 1, cards: 40);
        Assert.True(await Enter(1));
        await Run(1);
        var rows = await Task.WhenAll(Enumerable.Range(2, 39).Select(Row));
        Later(1);
        List<CountingViewReader.ReadCall> calls = [];
        var reader = new CountingViewReader(_views.Views, calls);
        var limiter = new AgentWipLimiter(_queue, new RunningCardAgents(reader, new CardAgentIndex(), _files, _wakes, _views.Slice.Clock), _views.Slice.Profiles, reader, _load);

        foreach (var row in rows)
        {
            Assert.False((await limiter.Enter(row, since: null, Token)).Value);
        }

        string[] once = [ViewNames.BoardCardHistory, ViewNames.BoardCards, ViewNames.Launches];
        Assert.Equal(once, calls.Where(static c => string.Equals(c.Method, "List", StringComparison.Ordinal)).Select(static c => c.View).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_unreadable_profile_starts_nothing()
    {
        await Start(limit: 1, cards: 1);
        _views.Slice.Profiles.Live = SindriErrors.ProfileInvalid.With("bad yaml");

        Assert.Equal("SND-PROFILE-002", (await Limiter.Enter(await Row(1), since: null, Token)).Error.Code);
    }
}
