using Aw.Meta.Core.HookCosts;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.HookCosts;

// A call the budget skip answered (the record's "skip":1) did not run the hook: the report counts it apart, and it moves no
// budget figure, so a hook that is skipped stays over, and skipped, for the rest of its session.
public sealed class HookBudgetSkippedCallsTests
{
    [Fact, Trait("Lane", "unit")]
    public void A_record_with_skip_1_is_a_budget_skip_and_one_without_is_not()
    {
        var batch = HookCostLines.Parse(HookCostLine.Of("prompt-sort", us: 300, skip: true) + HookCostLine.Of("prompt-sort", us: 300));

        Assert.Equal([true, false], batch.Records.Select(static r => r.BudgetSkip));
        Assert.Equal(HookCostSkips.None, batch.Skips);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_row_counts_skipped_calls_apart_and_keeps_them_out_of_every_other_figure()
    {
        var records = HookCostLines.Parse(
            HookCostLine.Of("prompt-sort", us: 2_000_000, outBytes: 40)
            + HookCostLine.Of("prompt-sort", us: 300, skip: true)
            + HookCostLine.Of("prompt-sort", us: null, skip: true)).Records;

        var row = Assert.Single(HookCostStats.Rows(records));

        Assert.Equal((1, 2, 0), (row.Calls, row.BudgetSkips, row.UnknownTime));
        Assert.Equal((2000d, 2000d, 2000d, 40L), (row.P50Ms, row.P95Ms, row.TotalMs, row.OutBytes));
        Assert.Equal([new HookRcCount(0, 1)], row.Rc);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_hook_with_only_skipped_calls_still_has_a_row()
    {
        var row = Assert.Single(HookCostStats.Rows(HookCostLines.Parse(HookCostLine.Of("prompt-sort", us: 300, skip: true)).Records));

        Assert.Equal((0, 1, 0d), (row.Calls, row.BudgetSkips, row.TotalMs));
        Assert.Null(row.P95Ms);
        Assert.Empty(row.Rc);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Skipped_calls_move_no_budget_so_the_hook_stays_over_and_skipped()
    {
        var files = new InMemoryHookCostFiles();
        var store = new InMemoryHookBudgetStore
        {
            Defaults = """{"default":{"durationMs":1000,"calls":30},"advisory":["prompt-sort"]}""",
            Box = """{"hooks":{"prompt-sort":{"enforce":"skip"}}}""",
        };
        var clock = new ManualClock(A.At(60));
        var ran = string.Concat(Enumerable.Repeat(HookCostLine.Of("prompt-sort", us: 2_000_000), 20));
        files.Put("s-1", ran, clock.GetUtcNow());
        var first = await new HookBudgetCheck(files, store, clock).Run(CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(1));

        // The wrapper now skips the hook: fifty fast records marked skip. Counted in, they would pull the p95 under the budget
        // and push the calls over theirs.
        files.Put("s-1", ran + string.Concat(Enumerable.Repeat(HookCostLine.Of("prompt-sort", us: 300, skip: true), 50)), clock.GetUtcNow());
        var second = await new HookBudgetCheck(files, store, clock).Run(CancellationToken.None);

        Assert.True(first.IsSuccess && second.IsSuccess);
        Assert.Empty(second.Value.Notices);
        var entry = Assert.Single(second.Value.Over);
        Assert.Equal((HookBudgetKeys.DurationMs, 2000L), (entry.Key, entry.Value));
        Assert.Equal("enforce skip\ndurationMs 2000 1000\n", Assert.Single(store.Flags).Text);
    }
}
