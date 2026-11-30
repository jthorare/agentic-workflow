using System.Text.Json;
using Aw.Meta.Core.HookCosts;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.HookCosts;

// A call the hook's own watchdog ended (the record's "wd":1) lasted as long as the watchdog allows, so its time says
// nothing about the hook. It is counted apart, against its own budget (watchdogKills), and is in no percentile: one kill
// no longer puts a session over the time budget (issue 4630, item 5). The kill budget never skips a hook.
public sealed class HookWatchdogKillTests
{
    private const string Defaults = """{"default":{"durationMs":10000,"watchdogKills":3},"advisory":["sindri-tasks"],"mandatory":["done-gate"]}""";

    private readonly InMemoryHookCostFiles _files = new();
    private readonly InMemoryHookBudgetStore _store = new() { Defaults = Defaults };
    private readonly ManualClock _clock = new(A.At(60));

    // A call the watchdog ended 2 ms after the 10 s budget.
    private static string Kills(string hook, int count) => string.Concat(Enumerable.Repeat(HookCostLine.Of(hook, us: 10_002_000, wd: true), count));

    private static string Calls(string hook, int count, long us) => string.Concat(Enumerable.Repeat(HookCostLine.Of(hook, us: us), count));

    private async Task<HookBudgetOutcome> Check(string records)
    {
        _files.Put("s-1", records, _clock.GetUtcNow());
        var result = await new HookBudgetCheck(_files, _store, _clock).Run(CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        _clock.Advance(TimeSpan.FromMinutes(1));
        return result.Value;
    }

    [Fact, Trait("Lane", "unit")]
    public void A_record_with_wd_1_is_a_watchdog_kill_and_one_without_is_not()
    {
        var batch = HookCostLines.Parse(HookCostLine.Of("done-gate", us: 10_002_000, wd: true) + HookCostLine.Of("done-gate", us: 10_002_000));

        Assert.Equal([true, false], batch.Records.Select(static r => r.WatchdogKill));
        Assert.Equal(HookCostSkips.None, batch.Skips);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_row_counts_kills_apart_inside_the_calls_and_keeps_their_time_out_of_the_percentiles()
    {
        var records = HookCostLines.Parse(
            HookCostLine.Of("done-gate", us: 40_000, outBytes: 7)
            + HookCostLine.Of("done-gate", us: 60_000)
            + HookCostLine.Of("done-gate", us: 10_002_000, wd: true)).Records;

        var row = Assert.Single(HookCostStats.Rows(records));

        Assert.Equal((3, 1, 0, 0), (row.Calls, row.WatchdogKills, row.UnknownTime, row.BudgetSkips));
        Assert.Equal((40d, 60d, 10102d, 7L), (row.P50Ms, row.P95Ms, row.TotalMs, row.OutBytes));
        Assert.Equal([new HookRcCount(0, 3)], row.Rc);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_hook_with_only_kills_has_no_percentile()
    {
        var row = Assert.Single(HookCostStats.Rows(HookCostLines.Parse(Kills("done-gate", 2)).Records));

        Assert.Equal((2, 2), (row.Calls, row.WatchdogKills));
        Assert.Null(row.P50Ms);
        Assert.Null(row.P95Ms);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task One_kill_two_ms_past_the_time_budget_puts_nothing_over()
    {
        var outcome = await Check(Calls("done-gate", 3, us: 55_000) + Kills("done-gate", 1));

        Assert.Empty(outcome.Over);
        Assert.Empty(outcome.Notices);
        Assert.Null(outcome.Line());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task As_many_kills_as_the_budget_are_not_over_and_one_more_is_with_its_own_notice()
    {
        var atBudget = await Check(Kills("done-gate", 3));
        var over = await Check(Kills("done-gate", 4));

        Assert.Empty(atBudget.Over);
        var entry = Assert.Single(over.Over);
        Assert.Equal(("done-gate", HookBudgetKeys.WatchdogKills, 4L, 3L), (entry.Hook, entry.Key, entry.Value, entry.Limit));
        Assert.Equal(
            "hook done-gate is over budget in session s-1: watchdog kills 4 > 3. To change the budget, set AW_HOOK_BUDGET_DONE_GATE_WATCHDOGKILLS, or hooks.done-gate.watchdogKills in " + InMemoryHookBudgetStore.BoxPath,
            Assert.Single(over.Notices).Text);
        Assert.Equal("1 over budget (done-gate watchdog kills 4 > 3, set AW_HOOK_BUDGET_DONE_GATE_WATCHDOGKILLS)", over.Line());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_variable_raises_the_kill_budget_and_the_hook_comes_back_with_one_notice()
    {
        _ = await Check(Kills("done-gate", 4));

        _store.Environment["AW_HOOK_BUDGET_DONE_GATE_WATCHDOGKILLS"] = "10";
        var back = await Check(Kills("done-gate", 4));

        Assert.Empty(back.Over);
        var notice = Assert.Single(back.Notices);
        Assert.False(notice.Over);
        Assert.Equal("hook done-gate is back under budget in session s-1: watchdog kills 4 <= 10 (AW_HOOK_BUDGET_DONE_GATE_WATCHDOGKILLS, hooks.done-gate.watchdogKills)", notice.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hook_entry_in_the_box_file_sets_its_own_kill_budget_and_0_means_none()
    {
        _store.Box = """{"hooks":{"done-gate":{"watchdogKills":1},"prompt-sort":{"watchdogKills":0}}}""";

        var outcome = await Check(Kills("done-gate", 2) + Kills("prompt-sort", 9));

        var entry = Assert.Single(outcome.Over);
        Assert.Equal(("done-gate", HookBudgetKeys.WatchdogKills, 2L, 1L), (entry.Hook, entry.Key, entry.Value, entry.Limit));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Slow_calls_the_watchdog_did_not_end_still_count_against_the_time_budget()
    {
        var outcome = await Check(HookCostLine.Of("done-gate", us: 12_100_000) + Kills("done-gate", 1));

        var entry = Assert.Single(outcome.Over);
        Assert.Equal((HookBudgetKeys.DurationMs, 12100L), (entry.Key, entry.Value));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Over_the_kill_budget_alone_never_puts_the_skip_line_in_the_flag_even_with_enforce_skip()
    {
        // Twenty fast timed calls, so the session holds enough calls to skip on: only the kill budget is over.
        _store.Box = """{"hooks":{"sindri-tasks":{"enforce":"skip"}}}""";

        var outcome = await Check(Calls("sindri-tasks", 20, us: 30_000) + Kills("sindri-tasks", 4));

        Assert.Equal("watchdogKills 4 3\n", Assert.Single(_store.Flags).Text);
        Assert.DoesNotContain("skipped", Assert.Single(outcome.Notices).Text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Over_the_time_budget_too_the_skip_line_comes_from_the_time_budget_and_only_its_notice_says_skipped()
    {
        _store.Box = """{"hooks":{"sindri-tasks":{"enforce":"skip"}}}""";

        var outcome = await Check(Calls("sindri-tasks", 20, us: 11_000_000) + Kills("sindri-tasks", 4));

        Assert.Equal("enforce skip\ndurationMs 11000 10000\nwatchdogKills 4 3\n", Assert.Single(_store.Flags).Text);
        Assert.Contains("skipped", Assert.Single(outcome.Notices, static n => n.Key == HookBudgetKeys.DurationMs).Text, StringComparison.Ordinal);
        Assert.DoesNotContain("skipped", Assert.Single(outcome.Notices, static n => n.Key == HookBudgetKeys.WatchdogKills).Text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Kills_do_not_count_toward_the_twenty_timed_calls_a_skip_waits_for()
    {
        _store.Box = """{"hooks":{"sindri-tasks":{"enforce":"skip"}}}""";

        _ = await Check(Calls("sindri-tasks", 19, us: 11_000_000) + Kills("sindri-tasks", 1));

        Assert.Equal("durationMs 11000 10000\n", Assert.Single(_store.Flags).Text);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_checked_in_file_allows_three_kills_a_session_for_every_hook()
    {
        using var document = JsonDocument.Parse(CheckedInBudgets.Text());
        var root = document.RootElement;

        Assert.Equal(3, root.GetProperty("default").GetProperty(HookBudgetKeys.WatchdogKills).GetInt64());
        Assert.DoesNotContain(root.GetProperty("hooks").EnumerateObject(), static hook => hook.Value.TryGetProperty(HookBudgetKeys.WatchdogKills, out _));
        Assert.Contains(HookBudgetKeys.WatchdogKills, HookBudgetKeys.All, StringComparer.Ordinal);
    }
}
