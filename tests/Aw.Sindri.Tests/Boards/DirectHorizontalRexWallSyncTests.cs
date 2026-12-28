using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.TerminalSocket;
using Aw.Sindri.Host.Catalog;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Direct horizontal Rex Wall sync and 12-WS terminal cap (boards spec PR 12, TP-34):
/// proves `round(100 * remaining / (remaining + 1))` produces `[75, 67, 50]` for 4 equal columns,
/// `--rebuild`, partial-sync `SND-BOARD-006`, `(actor, target, code)` audit events, rejection of `-S`/`-C`/`..`,
/// and the server-side 12-stream WebSocket concurrency cap.
/// </summary>
public sealed class DirectHorizontalRexWallSyncTests : IDisposable
{
    private readonly string _binDir;
    private readonly RecordingToolRunner _runner = new();

    public DirectHorizontalRexWallSyncTests()
    {
        _binDir = Path.Combine(Path.GetTempPath(), "aw-rex-wall-" + RealTime.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(_binDir);
        File.WriteAllText(Path.Combine(_binDir, "rex"), "#!/bin/sh\nexit 0\n");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_binDir))
        {
            Directory.Delete(_binDir, recursive: true);
        }
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(1, new int[0])]
    [InlineData(2, new[] { 50 })]
    [InlineData(3, new[] { 67, 50 })]
    [InlineData(4, new[] { 75, 67, 50 })]
    [InlineData(6, new[] { 83, 80, 75, 67, 50 })]
    [InlineData(8, new[] { 88, 86, 83, 80, 75, 67, 50 })]
    public void Horizontal_split_ratios_follow_round_100_remaining_over_remaining_plus_one(int panes, int[] expected) =>
        Assert.Equal(expected, RexWallRatios.HorizontalSplits(panes));

    [Fact, Trait("Lane", "unit")]
    public async Task Sync_creates_four_equal_horizontal_columns_with_ratios_75_67_50_and_never_calls_meta_launch()
    {
        var sync = new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []);
        var plan = new RexWallSyncPlan(
            "brd-1-wall",
            "/work/agentic-workflow",
            Rebuild: false,
            [
                new("claude-code/s1", "sindri", "s1", RexBlock: null),
                new("antigravity/s2", "sindri", "s2", RexBlock: null),
                new("codex/s3", "sindri", "s3", RexBlock: null),
                new("cursor/s4", "sindri", "s4", RexBlock: null),
            ],
            []);

        var result = await sync.Sync(plan, Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal([75, 67, 50], result.Value.SplitRatios);
        Assert.Equal(4, result.Value.TiledTargets.Count);
        Assert.Null(result.Value.WarningCode);
        Assert.DoesNotContain(_runner.Calls, c => c.File.Contains("meta-launch", StringComparison.OrdinalIgnoreCase));

        var splitRatios = _runner.Calls
            .Where(static c => c.Args.Contains("split", StringComparer.Ordinal))
            .Select(static c =>
            {
                var idx = Array.IndexOf(c.Args, "--ratio");
                return int.Parse(c.Args[idx + 1], CultureInfo.InvariantCulture);
            })
            .ToList();
        Assert.Equal([75, 67, 50], splitRatios);
        Assert.All(_runner.Calls, c =>
        {
            Assert.Contains("--autostart=false", c.Args, StringComparer.Ordinal);
            Assert.Contains("--timeout", c.Args, StringComparer.Ordinal);
        });
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Rebuild_kills_existing_wall_session_before_recreating_it()
    {
        _runner.ExistingSessionId = "rex-old-1";
        var sync = new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []);
        var plan = new RexWallSyncPlan("brd-1-wall", "/work/agentic-workflow", Rebuild: true, [new("claude-code/s1", "sindri", "s1", RexBlock: null)], []);

        var result = await sync.Sync(plan, Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Contains(_runner.Calls, c => c.Args.Contains("kill", StringComparer.Ordinal) && c.Args.Contains("rex-old-1", StringComparer.Ordinal));
        Assert.Contains(_runner.Calls, c => c.Args.Contains("new", StringComparer.Ordinal) && c.Args.Contains("brd-1-wall", StringComparer.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task External_non_tmux_rex_panes_are_focused_separately_and_surface_partial_sync_snd_board_006()
    {
        var sync = new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []);
        var plan = new RexWallSyncPlan(
            "brd-1-wall",
            "/work/agentic-workflow",
            Rebuild: false,
            [new("claude-code/s1", "sindri", "s1", RexBlock: null), new("codex/s2", "sindri", "s2", RexBlock: null)],
            [new("antigravity/s3", TmuxSocket: null, TmuxSession: null, RexBlock: "blk-ext-9")]);

        var result = await sync.Sync(plan, Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(SindriErrors.RexWallPartialSync.Code, result.Value.WarningCode);
        Assert.Equal(["blk-ext-9"], result.Value.ExternalRexBlocks);
        Assert.Equal([50], result.Value.SplitRatios);
        Assert.Contains(_runner.Calls, c => c.Args.Contains("focus", StringComparer.Ordinal) && c.Args.Contains("blk-ext-9", StringComparer.Ordinal));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("-S")]
    [InlineData("-C")]
    [InlineData("..")]
    [InlineData("a..b")]
    [InlineData("../evil")]
    public async Task Sync_rejects_flag_injection_and_traversal_in_session_and_block_ids(string bad)
    {
        var sync = new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []);
        var badSession = await sync.Sync(new RexWallSyncPlan(bad, "/work", Rebuild: false, [], []), Token);
        var badBlock = await sync.Sync(new RexWallSyncPlan("good-wall", "/work", Rebuild: false, [], [new("agy/1", TmuxSocket: null, TmuxSession: null, RexBlock: bad)]), Token);
        var badTmux = await sync.Sync(new RexWallSyncPlan("good-wall", "/work", Rebuild: false, [new("claude/1", "sindri", bad, RexBlock: null)], []), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, badSession.Error.Code);
        Assert.Equal(SindriErrors.InvalidInput.Code, badBlock.Error.Code);
        Assert.Equal(SindriErrors.InvalidInput.Code, badTmux.Error.Code);
        Assert.Empty(_runner.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_sync_adds_only_the_agent_the_wall_does_not_show()
    {
        _runner.ExistingSessionId = "rex-wall-1";
        _runner.WallBlocks = Blocks(("blk-a", "aw:default|s1", "placed"));

        var result = await Sync(Tmux("s1"), Tmux("s2"));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var split = Assert.Single(_runner.Calls, IsSplit);
        Assert.Contains("=s2", split.Args, StringComparer.Ordinal);
        Assert.Equal("aw:default|s2", After(split.Args, "--label"));
        Assert.Equal("blk-a", After(split.Args, "-b"));
        Assert.DoesNotContain(_runner.Calls, static c => c.Args.Contains("new", StringComparer.Ordinal) || c.Args.Contains("kill", StringComparer.Ordinal));
        Assert.Equal(["claude-code/s1", "claude-code/s2"], result.Value.TiledTargets);
        Assert.Equal([50], result.Value.SplitRatios);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_sync_with_nothing_new_splits_nothing()
    {
        _runner.ExistingSessionId = "rex-wall-1";
        _runner.WallBlocks = Blocks(("blk-a", "aw:default|s1", "placed"));

        var result = await Sync(Tmux("s1"));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.DoesNotContain(_runner.Calls, IsSplit);
        Assert.Equal(["claude-code/s1"], result.Value.TiledTargets);
        Assert.Empty(result.Value.SplitRatios);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_detached_block_is_not_on_the_wall_so_its_agent_is_added_again()
    {
        _runner.ExistingSessionId = "rex-wall-1";
        _runner.WallBlocks = Blocks(("blk-a", "aw:default|s1", "placed"), ("blk-b", "aw:default|s2", "detached"));

        var result = await Sync(Tmux("s1"), Tmux("s2"));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal("aw:default|s2", After(Assert.Single(_runner.Calls, IsSplit).Args, "--label"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_same_tmux_session_name_on_another_socket_is_another_agent()
    {
        _runner.ExistingSessionId = "rex-wall-1";
        _runner.WallBlocks = Blocks(("blk-a", "aw:default|s1", "placed"));

        var result = await Sync(Tmux("s1"), new RexWallPane("codex/s1", "sindri", "s1", RexBlock: null));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal("aw:sindri|s1", After(Assert.Single(_runner.Calls, IsSplit).Args, "--label"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_wall_labels_every_block_so_the_next_sync_knows_it()
    {
        var result = await Sync(Tmux("s1"), Tmux("s2"));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var rename = Assert.Single(_runner.Calls, static c => c.Args.Contains("rename", StringComparer.Ordinal));
        Assert.Equal(["blk-0", "aw:default|s1"], rename.Args[^2..]);
        var split = Assert.Single(_runner.Calls, IsSplit);
        Assert.Equal("aw:default|s2", After(split.Args, "--label"));
        Assert.Equal("blk-0", After(split.Args, "-b"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_split_on_an_existing_wall_keeps_the_wall()
    {
        _runner.ExistingSessionId = "rex-wall-1";
        _runner.WallBlocks = Blocks(("blk-a", "aw:default|s1", "placed"));
        _runner.FailSplits = true;

        var result = await Sync(Tmux("s1"), Tmux("s2"));

        Assert.True(result.IsError);
        Assert.DoesNotContain(_runner.Calls, static c => c.Args.Contains("kill", StringComparer.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_split_on_a_wall_just_made_removes_it()
    {
        _runner.FailSplits = true;

        var result = await Sync(Tmux("s1"), Tmux("s2"));

        Assert.True(result.IsError);
        Assert.Contains(_runner.Calls, static c => c.Args.Contains("kill", StringComparer.Ordinal) && c.Args.Contains("rex-wall-1", StringComparer.Ordinal));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"sessions":[]}""")]
    public async Task A_wall_whose_blocks_cannot_be_read_is_an_error_and_nothing_is_added(string answer)
    {
        _runner.ExistingSessionId = "rex-wall-1";
        _runner.WallBlocks = answer;

        var result = await Sync(Tmux("s1"));

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.RexUnavailable.Code, result.Error.Code);
        Assert.DoesNotContain(_runner.Calls, static c => IsSplit(c) || c.Args.Contains("new", StringComparer.Ordinal) || c.Args.Contains("kill", StringComparer.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unreadable_session_list_makes_no_second_wall()
    {
        _runner.SessionList = "not json";

        var result = await Sync(Tmux("s1"));

        Assert.True(result.IsError);
        Assert.DoesNotContain(_runner.Calls, static c => c.Args.Contains("new", StringComparer.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void TerminalSocketLimiter_allows_12_concurrent_streams_and_refuses_the_13th()
    {
        var limiter = new TerminalSocketLimiter();
        Assert.Equal(12, limiter.MaxConcurrent);

        var leases = new List<IDisposable>();
        for (var i = 0; i < 12; i++)
        {
            var lease = limiter.TryAcquire();
            Assert.NotNull(lease);
            leases.Add(lease);
        }

        Assert.Null(limiter.TryAcquire());

        leases[0].Dispose();
        using var reopened = limiter.TryAcquire();
        Assert.NotNull(reopened);

        foreach (var lease in leases.Skip(1))
        {
            lease.Dispose();
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void SyncRexWall_is_registered_in_the_host_command_catalog_for_the_owner()
    {
        var row = Assert.Single(BoardRows.All, static r => r.Action == ActionId.From("SyncRexWall"));
        Assert.Equal(typeof(SyncRexWallRequest), row.CommandType);
        Assert.Equal("POST", row.Method);
        Assert.Equal("/sindri/boards/{board}/wall", row.Route);
        Assert.True(row.ReadsViews);
        Assert.False(row.SessionOk);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Rejects_dash_prefixed_pane_cwd()
    {
        var sync = new RexCliWallSync(_runner, _ => _binDir, [_binDir]);
        var plan = new RexWallSyncPlan(
            "brd-1-wall",
            "/tmp/repo",
            Rebuild: false,
            [new RexWallPane("claude-code/s1", TmuxSocket: null, "snd-1", RexBlock: null, "-bad")],
            []);

        var bad = await sync.Sync(plan, Token);

        Assert.True(bad.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, bad.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Native_rex_blocks_with_window_ids_are_moved_and_tiled_into_two_row_grid_and_placeholder_closed()
    {
        for (var i = 1; i <= 6; i++)
        {
            var n = i.ToString(CultureInfo.InvariantCulture);
            _runner.BlocksByWindow["win-" + n] = ["blk-" + n];
            _runner.InspectByBlock["blk-" + n] = $$$"""{"session_id":"sess-{{{n}}}","block":{"block_id":"blk-{{{n}}}","flavor":"com.superlogical.terminal.shell","placement":"placed","window_id":"win-{{{n}}}","owner":"client-app"}}""";
        }

        _runner.NewResponse = """{"session_id":"sess-wall","initial_windows":[{"window_id":"win-0","block_ids":["blk-placeholder"]}]}""";
        var sync = new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []);
        var plan = new RexWallSyncPlan(
            "web-app-wall",
            "/work/web-app",
            Rebuild: false,
            [],
            [.. Enumerable.Range(1, 6).Select(static i => new RexWallPane("claude-code/s" + i.ToString(CultureInfo.InvariantCulture), TmuxSocket: null, TmuxSession: null, RexBlock: "blk-" + i.ToString(CultureInfo.InvariantCulture)))]);

        var result = await sync.Sync(plan, Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Null(result.Value.WarningCode);
        Assert.Equal(6, result.Value.TiledTargets.Count);
        Assert.Empty(result.Value.ExternalRexBlocks);
        Assert.Equal([67, 50], result.Value.SplitRatios);
        Assert.Equal(6, _runner.Calls.Count(static c => c.Args.Contains("window", StringComparer.Ordinal) && c.Args.Contains("move", StringComparer.Ordinal)));
        Assert.Contains(_runner.Calls, static c => c.Args.Contains("below", StringComparer.Ordinal) && c.Args.Contains("blk-4", StringComparer.Ordinal));
        Assert.Contains(_runner.Calls, static c => c.Args.Contains("close", StringComparer.Ordinal) && c.Args.Contains("blk-placeholder", StringComparer.Ordinal));
        Assert.Contains(_runner.Calls, static c => c.Args.Contains("session.select", StringComparer.Ordinal) && c.Args.Contains("session_id=sess-wall", StringComparer.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_block_in_a_multi_block_window_is_never_moved_and_stays_focus_only()
    {
        _runner.InspectByBlock["blk-solo"] = Inspect("blk-solo", "sess-a", "win-solo");
        _runner.InspectByBlock["blk-shared"] = Inspect("blk-shared", "sess-b", "win-shared");
        _runner.BlocksByWindow["win-solo"] = ["blk-solo"];
        _runner.BlocksByWindow["win-shared"] = ["blk-shared", "blk-sibling"];
        _runner.NewResponse = """{"session_id":"sess-wall","initial_windows":[{"window_id":"win-0","block_ids":["blk-placeholder"]}]}""";
        var sync = new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []);
        var plan = new RexWallSyncPlan("web-app-wall", "/work/web-app", Rebuild: false, [], [Rex("blk-solo"), Rex("blk-shared")]);

        var result = await sync.Sync(plan, Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var moves = _runner.Calls.Where(static c => c.Args.Contains("window", StringComparer.Ordinal) && c.Args.Contains("move", StringComparer.Ordinal)).ToList();
        var only = Assert.Single(moves);
        Assert.Contains("win-solo", only.Args, StringComparer.Ordinal);
        Assert.DoesNotContain(_runner.Calls, static c => c.Args.Contains("win-shared", StringComparer.Ordinal) && c.Args.Contains("move", StringComparer.Ordinal));
        Assert.Equal(["blk-shared"], result.Value.ExternalRexBlocks);
        Assert.Equal(SindriErrors.RexWallPartialSync.Code, result.Value.WarningCode);
        Assert.Contains(_runner.Calls, static c => c.Args.Contains("focus", StringComparer.Ordinal) && c.Args.Contains("blk-shared", StringComparer.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_window_move_records_the_original_session_and_window_of_each_moved_block()
    {
        _runner.InspectByBlock["blk-solo"] = Inspect("blk-solo", "sess-a", "win-solo");
        _runner.BlocksByWindow["win-solo"] = ["blk-solo"];
        _runner.NewResponse = """{"session_id":"sess-wall","initial_windows":[{"window_id":"win-0","block_ids":["blk-placeholder"]}]}""";
        var sync = new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []);

        var result = await sync.Sync(new RexWallSyncPlan("web-app-wall", "/work/web-app", Rebuild: false, [], [Rex("blk-solo")]), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var moved = Assert.Single(result.Value.Moved ?? []);
        Assert.Equal(new RexWallMove("blk-solo", "sess-a", "win-solo", "sess-wall"), moved);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_window_whose_move_failed_is_reported_external_not_tiled()
    {
        _runner.InspectByBlock["blk-solo"] = Inspect("blk-solo", "sess-a", "win-solo");
        _runner.BlocksByWindow["win-solo"] = ["blk-solo"];
        _runner.FailWindowMoves = true;
        _runner.NewResponse = """{"session_id":"sess-wall","initial_windows":[{"window_id":"win-0","block_ids":["blk-placeholder"]}]}""";
        var sync = new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []);

        var result = await sync.Sync(new RexWallSyncPlan("web-app-wall", "/work/web-app", Rebuild: false, [], [Rex("blk-solo")]), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Empty(result.Value.TiledTargets);
        Assert.Equal(["blk-solo"], result.Value.ExternalRexBlocks);
        Assert.Empty(result.Value.Moved ?? []);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_sync_hands_the_planned_windows_over_before_it_moves_any()
    {
        _runner.InspectByBlock["blk-solo"] = Inspect("blk-solo", "sess-a", "win-solo");
        _runner.BlocksByWindow["win-solo"] = ["blk-solo"];
        _runner.NewResponse = """{"session_id":"sess-wall","initial_windows":[{"window_id":"win-0","block_ids":["blk-placeholder"]}]}""";
        var sync = new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []);
        var seen = new List<(int MovesSoFar, IReadOnlyList<RexWallMove> Planned)>();
        var plan = new RexWallSyncPlan("web-app-wall", "/work/web-app", Rebuild: false, [], [Rex("blk-solo")])
        {
            BeforeMoves = (planned, _) =>
            {
                seen.Add((_runner.Calls.Count(IsWindowMove), planned));
                return ValueTask.FromResult<Kernel.Result<Kernel.Unit>>(Kernel.Unit.Value);
            },
        };

        var result = await sync.Sync(plan, Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var (movesSoFar, planned) = Assert.Single(seen);
        Assert.Equal(0, movesSoFar);
        Assert.Equal(new RexWallMove("blk-solo", "sess-a", "win-solo", "sess-wall"), Assert.Single(planned));
        Assert.Equal(1, _runner.Calls.Count(IsWindowMove));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_record_stops_the_sync_before_any_window_moves()
    {
        _runner.InspectByBlock["blk-solo"] = Inspect("blk-solo", "sess-a", "win-solo");
        _runner.BlocksByWindow["win-solo"] = ["blk-solo"];
        _runner.NewResponse = """{"session_id":"sess-wall","initial_windows":[{"window_id":"win-0","block_ids":["blk-placeholder"]}]}""";
        var sync = new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []);
        var plan = new RexWallSyncPlan("web-app-wall", "/work/web-app", Rebuild: false, [], [Rex("blk-solo")])
        {
            BeforeMoves = (_, _) => ValueTask.FromResult<Kernel.Result<Kernel.Unit>>(SindriErrors.NotRunning.With("ledger closed")),
        };

        var result = await sync.Sync(plan, Token);

        Assert.True(result.IsError);
        Assert.DoesNotContain(_runner.Calls, IsWindowMove);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_window_whose_block_list_cannot_be_read_is_left_in_place()
    {
        _runner.InspectByBlock["blk-solo"] = Inspect("blk-solo", "sess-a", "win-unlisted");
        _runner.NewResponse = """{"session_id":"sess-wall","initial_windows":[{"window_id":"win-0","block_ids":["blk-placeholder"]}]}""";
        var sync = new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []);

        var result = await sync.Sync(new RexWallSyncPlan("web-app-wall", "/work/web-app", Rebuild: false, [], [Rex("blk-solo")]), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.DoesNotContain(_runner.Calls, static c => c.Args.Contains("window", StringComparer.Ordinal) && c.Args.Contains("move", StringComparer.Ordinal));
        Assert.Equal(["blk-solo"], result.Value.ExternalRexBlocks);
        Assert.Empty(result.Value.Moved ?? []);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task SyncRexWallService_writes_the_moved_blocks_origin_into_the_audit_event()
    {
        _runner.InspectByBlock["blk-solo"] = Inspect("blk-solo", "sess-a", "win-solo");
        _runner.BlocksByWindow["win-solo"] = ["blk-solo"];
        _runner.NewResponse = """{"session_id":"sess-wall","initial_windows":[{"window_id":"win-0","block_ids":["blk-placeholder"]}]}""";
        var h = await BoardsHarness.Start();
        using (h.Human())
        {
            _ = await h.Reads().Handle(new GetBoardsRequest(), Token);
            await h.CatchUp();
            var now = h.Slice.Clock.GetUtcNow();
            var snapshot = new InMemorySessionSnapshot();
            snapshot.Publish(new SessionSnapshot([Observed("antigravity", "s2", new HostInfo("rex", "Rex") { RexBlock = "blk-solo" }, now)], [], [], now));
            var collector = new BoardWallCollector(h.Views.Views, snapshot, new FakeFleetStates(), h.Slice.Profiles);
            var audit = new BoardWallAudit(h.Slice.Callers, h.Slice.Held, h.Slice.Store, h.Slice.Events);
            var service = new SyncRexWallService(h.Slice.Callers, collector, new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []), audit, new RexWallMoveLog(h.Slice.Store, h.Slice.Events));

            var synced = await service.Handle(new SyncRexWallRequest(BoardsHarness.AwBoard, Rebuild: false), Token);

            Assert.True(synced.IsSuccess, synced.IsError ? synced.Error.ToString() : null);
            var codes = h.Slice.Store.Events.Where(static e => string.Equals(e.Envelope.Type, EventTypes.RexWallSynced, StringComparison.Ordinal)).Select(e => h.Slice.Events.Payload<RexWallSynced>(e).Value.Code).ToList();
            Assert.Equal([RexWallOutstanding.MovingCode, "ok"], codes);
            var auditEvent = h.Slice.Store.Events.Last(e => string.Equals(e.Envelope.Type, EventTypes.RexWallSynced, StringComparison.Ordinal));
            var payload = h.Slice.Events.Payload<RexWallSynced>(auditEvent).Value;
            Assert.Equal(new RexWallMove("blk-solo", "sess-a", "win-solo", "sess-wall"), Assert.Single(payload.Moved ?? []));
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_rebuild_is_refused_while_the_wall_holds_moved_windows_and_kills_nothing()
    {
        var h = await BoardsHarness.Start();
        using (h.Human())
        {
            _ = await h.Reads().Handle(new GetBoardsRequest(), Token);
            await h.CatchUp();
            var collector = new BoardWallCollector(h.Views.Views, new InMemorySessionSnapshot(), new FakeFleetStates(), h.Slice.Profiles);
            var audit = new BoardWallAudit(h.Slice.Callers, h.Slice.Held, h.Slice.Store, h.Slice.Events);
            _ = await audit.Record(new WallAuditEntry(BoardsHarness.AwBoard, "ok", 1, 0, [new RexWallMove("blk-solo", "sess-a", "win-solo", "sess-wall")]), Token);
            var service = new SyncRexWallService(h.Slice.Callers, collector, new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []), audit, new RexWallMoveLog(h.Slice.Store, h.Slice.Events));

            var rebuilt = await service.Handle(new SyncRexWallRequest(BoardsHarness.AwBoard, Rebuild: true), Token);

            Assert.True(rebuilt.IsError);
            Assert.Equal(SindriErrors.InvalidInput.Code, rebuilt.Error.Code);
            Assert.Contains("--restore", rebuilt.Error.Message, StringComparison.Ordinal);
            Assert.Empty(_runner.Calls);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_project_or_custom_board_collects_no_session_that_is_only_in_its_repo_while_the_default_board_collects_it()
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();
        _ = await h.Reads().Handle(new GetBoardsRequest(), Token);
        var project = await h.Create().Handle(new CreateBoardRequest("Checkout", "agentic-workflow", "linear:project/abc-1"), Token);
        var custom = await h.Create().Handle(new CreateBoardRequest("Sprint 12", "agentic-workflow"), Token);
        await h.CatchUp();
        var now = h.Slice.Clock.GetUtcNow();
        var snapshot = new InMemorySessionSnapshot();
        snapshot.Publish(new SessionSnapshot([Observed("claude-code", "s1", new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts("sindri", "sindri", "s1", "%1") }, now)], [], [], now));
        var collector = new BoardWallCollector(h.Views.Views, snapshot, new FakeFleetStates(), h.Slice.Profiles);

        var onDefault = await collector.Collect(BoardId.From(BoardsHarness.AwBoard), rebuild: false, Token);
        var onProject = await collector.Collect(project.Value.Board.Id, rebuild: false, Token);
        var onCustom = await collector.Collect(custom.Value.Board.Id, rebuild: false, Token);

        _ = Assert.Single(onDefault.Value.TmuxPanes);
        Assert.Empty(onProject.Value.TmuxPanes);
        Assert.Empty(onCustom.Value.TmuxPanes);
    }

    private ValueTask<Kernel.Result<RexWallSyncOutcome>> Sync(params RexWallPane[] panes) =>
        new RexCliWallSync(_runner, name => name == "PATH" ? _binDir : null, systemFolders: []).Sync(new RexWallSyncPlan("brd-1-wall", "/work/repo", Rebuild: false, panes, []), Token);

    private static RexWallPane Tmux(string session) => new("claude-code/" + session, TmuxSocket: null, session, RexBlock: null);

    private static string Blocks(params (string Id, string Label, string Placement)[] blocks) =>
        "{\"blocks\":[" + string.Join(',', blocks.Select(static b => $$"""{"block_id":"{{b.Id}}","label":"{{b.Label}}","placement":"{{b.Placement}}"}""")) + "]}";

    private static bool IsSplit((string File, string[] Args) call) => call.Args.Contains("split", StringComparer.Ordinal);

    private static string After(string[] args, string flag) => args[Array.IndexOf(args, flag) + 1];

    private static bool IsWindowMove((string File, string[] Args) call) =>
        call.Args.Contains("window", StringComparer.Ordinal) && call.Args.Contains("move", StringComparer.Ordinal);

    private static RexWallPane Rex(string block) => new("claude-code/" + block, TmuxSocket: null, TmuxSession: null, RexBlock: block);

    private static string Inspect(string block, string session, string window) =>
        $$$"""{"session_id":"{{{session}}}","block":{"block_id":"{{{block}}}","flavor":"com.superlogical.terminal.shell","placement":"placed","window_id":"{{{window}}}","owner":"client-app"}}""";

    private static ObservedSession Observed(string provider, string id, HostInfo host, DateTimeOffset since) =>
        new(
            new SessionRef(AgentId.From(provider), SessionId.From(id)),
            Pid: 1000,
            StartTicks: 1,
            SessionState.Running,
            StateSource.Hook,
            since)
        {
            IdKnown = true,
            Host = host,
            Repo = RepoName.From("agentic-workflow"),
            Cwd = BoardsHarness.Aw,
        };

    private sealed class RecordingToolRunner : IToolRunner
    {
        private int _splits;

        internal string? ExistingSessionId { get; set; }

        internal string? NewResponse { get; set; }

        /// <summary>What `rex ls --json` answers instead of the list built from <see cref="ExistingSessionId"/>.</summary>
        internal string? SessionList { get; set; }

        /// <summary>What `rex block ls -s S --json` answers for the Wall.</summary>
        internal string WallBlocks { get; set; } = """{"blocks":[]}""";

        /// <summary>When true, every `rex split` exits non-zero.</summary>
        internal bool FailSplits { get; set; }

        internal Dictionary<string, string> InspectByBlock { get; } = new(StringComparer.Ordinal);

        /// <summary>The block ids `rex block ls -s S -w W --json` lists for window W.</summary>
        internal Dictionary<string, string[]> BlocksByWindow { get; } = new(StringComparer.Ordinal);

        /// <summary>When true, every `rex window move` exits non-zero (the window closed meanwhile).</summary>
        internal bool FailWindowMoves { get; set; }

        internal List<(string File, string[] Args)> Calls { get; } = [];

        // `rex block ls -s S -w W --json` lists a window's blocks; `rex ls --json` lists the sessions.
        private ToolRun List(string[] args)
        {
            if (args.Contains("block", StringComparer.Ordinal))
            {
                return args.Contains("-w", StringComparer.Ordinal) ? ListWindowBlocks(args) : new(ToolOutcome.Exited, 0, WallBlocks, string.Empty);
            }

            var body = ExistingSessionId is { } sid
                ? $$"""{"sessions":[{"session_id":"{{sid}}","label":"brd-1-wall"}]}"""
                : """{"sessions":[]}""";
            return new(ToolOutcome.Exited, 0, SessionList ?? body, string.Empty);
        }

        private ToolRun ListWindowBlocks(string[] args)
        {
            var ids = BlocksByWindow.GetValueOrDefault(args[Array.IndexOf(args, "-w") + 1]) ?? [];
            return new(ToolOutcome.Exited, 0, "{\"blocks\":[" + string.Join(',', ids.Select(static i => "{\"block_id\":\"" + i + "\"}")) + "]}", string.Empty);
        }

        private ToolRun Split()
        {
            if (FailSplits)
            {
                return new(ToolOutcome.Exited, 1, string.Empty, "no room");
            }

            _splits++;
            return new(ToolOutcome.Exited, 0, string.Create(CultureInfo.InvariantCulture, $"{{\"block_ids\":[\"blk-{_splits}\"]}}"), string.Empty);
        }

        private bool IsFailedWindowMove(string[] args) =>
            FailWindowMoves && args.Contains("window", StringComparer.Ordinal) && args.Contains("move", StringComparer.Ordinal);

        public ToolRun Run(string file, IReadOnlyList<string> arguments, TimeSpan timeout, ToolRunOptions? options = null, CancellationToken cancellationToken = default)
        {
            var args = arguments.ToArray();
            Calls.Add((file, args));

            if (args.Contains("version", StringComparer.Ordinal))
            {
                return new(ToolOutcome.Exited, 0, "rex 1.0.2-preview.2\n", string.Empty);
            }

            if (args.Contains("ls", StringComparer.Ordinal))
            {
                return List(args);
            }

            if (args.Contains("new", StringComparer.Ordinal))
            {
                return new(ToolOutcome.Exited, 0, NewResponse ?? """{"session_id":"rex-wall-1","initial_windows":[{"window_id":"win-0","block_ids":["blk-0"]}]}""", string.Empty);
            }

            if (args.Contains("split", StringComparer.Ordinal))
            {
                return Split();
            }

            if (IsFailedWindowMove(args))
            {
                return new(ToolOutcome.Exited, 1, string.Empty, "no such window");
            }

            if (args.Contains("inspect", StringComparer.Ordinal))
            {
                var found = args.FirstOrDefault(InspectByBlock.ContainsKey);
                var payload = found is not null ? InspectByBlock[found] : """{"session_id":"rex-ext","can_attach":true}""";
                return new(ToolOutcome.Exited, 0, payload, string.Empty);
            }

            return new(ToolOutcome.Exited, 0, "ok\n", string.Empty);
        }
    }
}
