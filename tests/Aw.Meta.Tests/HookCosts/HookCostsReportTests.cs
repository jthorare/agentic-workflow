using Aw.Meta.Core.HookCosts;
using Aw.Meta.Features.HookCosts;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.HookCosts;

// `aw-meta hook-costs`: calls, p50 and p95 wall time, bytes and exit codes per provider and hook, from the per-session record files.
public sealed class HookCostsReportTests
{
    private readonly InMemoryHookCostFiles _files = new();
    private readonly InMemoryHookBudgetStore _store = new();
    private readonly ManualClock _clock = new(A.At(60));

    private async Task<HookCostsResponse> Report(HookCostsRequest? request = null)
    {
        var service = new HookCostsService(_files, new HookBudgetCheck(_files, _store, _clock), _clock);
        var result = await service.Handle(request ?? new HookCostsRequest(), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    private void Fixture()
    {
        _files.Put(HookCostFixture.ClaudeSession, HookCostFixture.Claude);
        _files.Put(HookCostFixture.CodexSession, HookCostFixture.Codex);
        _files.Put(HookCostSession.NoSession, HookCostFixture.NoSession);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Calls_are_summed_per_provider_and_hook()
    {
        Fixture();

        var report = await Report();

        Assert.Equal(3, report.Sessions);
        Assert.Equal(12, report.Records);
        var claude = Assert.Single(report.Rows, static r => r.Provider == "claude" && r.Hook == "done-gate");
        Assert.Equal(2, claude.Calls);
        Assert.Equal(55.087, claude.P50Ms ?? 0, precision: 3);
        Assert.Equal(10002.311, claude.P95Ms ?? 0, precision: 3);
        Assert.Equal(10057.398, claude.TotalMs, precision: 3);
        var codex = Assert.Single(report.Rows, static r => r.Provider == "codex" && r.Hook == "done-gate");
        Assert.Equal(1, codex.Calls);
        Assert.Equal(139, codex.ErrBytes);
        var cursor = Assert.Single(report.Rows, static r => r.Provider == "cursor");
        Assert.Equal(96, cursor.OutBytes);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_exit_codes_are_counted_per_code()
    {
        Fixture();

        var report = await Report();

        var row = Assert.Single(report.Rows, static r => r.Provider == "codex" && r.Hook == "block-destructive");
        Assert.Equal([new HookRcCount(0, 1), new HookRcCount(2, 1)], row.Rc);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_call_with_an_unknown_time_is_counted_apart_and_never_as_zero()
    {
        _files.Put("s-1", HookCostLine.Of("trait-check-stop", us: null) + HookCostLine.Of("trait-check-stop", us: 40_000) + HookCostLine.Of("judge-health", us: null));

        var report = await Report();

        var timed = Assert.Single(report.Rows, static r => r.Hook == "trait-check-stop");
        Assert.Equal((2, 1, 40d, 40d), (timed.Calls, timed.UnknownTime, timed.P50Ms, timed.P95Ms));
        var untimed = Assert.Single(report.Rows, static r => r.Hook == "judge-health");
        Assert.Equal((1, 1), (untimed.Calls, untimed.UnknownTime));
        Assert.Null(untimed.P50Ms);
        Assert.Null(untimed.P95Ms);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_sessions_never_mix_when_one_is_asked_for()
    {
        _files.Put("s-a", HookCostLine.Of("done-gate", us: 1_000) + HookCostLine.Of("done-gate", us: 3_000));
        _files.Put("s-b", HookCostLine.Of("done-gate", us: 900_000));

        var a = await Report(new HookCostsRequest(Session: "s-a"));
        var b = await Report(new HookCostsRequest(Session: "s-b"));

        Assert.Equal((1, 2, 3d), (a.Sessions, Assert.Single(a.Rows).Calls, Assert.Single(a.Rows).P95Ms));
        Assert.Equal((1, 1, 900d), (b.Sessions, Assert.Single(b.Rows).Calls, Assert.Single(b.Rows).P95Ms));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_calls_with_no_session_are_their_own_file()
    {
        Fixture();

        var report = await Report(new HookCostsRequest(Session: HookCostSession.NoSession));

        Assert.Equal("rtk-rewrite", Assert.Single(report.Rows).Hook);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Skipped_lines_are_counted_and_never_summed()
    {
        _files.Put("s-1", HookCostLine.Of("done-gate", us: 1_000) + "garbage\n" + new string('x', HookCostLines.MaxLineBytes + 1) + "\n" + HookCostLine.Of("done-gate", us: 2_000).TrimEnd('\n'));

        var report = await Report();

        Assert.Equal(new HookCostSkips(CutOff: 1, Oversize: 1, Invalid: 1), report.Skipped);
        Assert.Equal(1, Assert.Single(report.Rows).Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Top_keeps_the_rows_with_the_most_wall_time()
    {
        _files.Put("s-1", HookCostLine.Of("fast", us: 1_000) + HookCostLine.Of("slow", us: 9_000_000) + HookCostLine.Of("middle", us: 50_000));

        var report = await Report(new HookCostsRequest(Top: 2));

        Assert.Equal(["slow", "middle"], report.Rows.Select(static r => r.Hook), StringComparer.Ordinal);
        Assert.Equal(3, report.Records);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Since_leaves_out_the_records_and_files_from_before()
    {
        var now = _clock.GetUtcNow();
        _files.Put("s-old", HookCostLine.Of("old-file", us: 1_000, ts: now.AddHours(-30).ToUnixTimeSeconds()), now.AddHours(-30));
        _files.Put("s-new", HookCostLine.Of("old-call", us: 1_000, ts: now.AddHours(-30).ToUnixTimeSeconds()) + HookCostLine.Of("new-call", us: 1_000, ts: now.AddMinutes(-5).ToUnixTimeSeconds()), now.AddMinutes(-5));

        var report = await Report(new HookCostsRequest(Since: TimeSpan.FromHours(24)));

        Assert.Equal(1, report.Sessions);
        Assert.Equal("new-call", Assert.Single(report.Rows).Hook);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Since_counts_a_record_whose_ts_is_no_date_as_invalid_and_reports_the_rest()
    {
        var now = _clock.GetUtcNow();
        _files.Put("s-1", HookCostLine.Of("done-gate", us: 1_000, ts: now.AddMinutes(-5).ToUnixTimeSeconds()) + HookCostLine.Of("broken", us: 1_000, ts: 253402300800), now);

        var report = await Report(new HookCostsRequest(Since: TimeSpan.FromHours(24)));

        Assert.Equal("done-gate", Assert.Single(report.Rows).Hook);
        Assert.Equal(new HookCostSkips(CutOff: 0, Oversize: 0, Invalid: 1), report.Skipped);
    }
}
