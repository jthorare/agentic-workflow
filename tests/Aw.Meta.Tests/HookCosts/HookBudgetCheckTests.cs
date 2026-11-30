using Aw.Meta.Core.HookCosts;
using Aw.Meta.Core.Ports;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.HookCosts;

// The budget check: per session, a hook over a budget gets one notice when it goes over and one when it comes back, a flag file
// while it is over, and a hook that must always run never gets a flag.
public sealed class HookBudgetCheckTests
{
    private const string OneSecond = """{"default":{"durationMs":1000}}""";

    private readonly InMemoryHookCostFiles _files = new();
    private readonly InMemoryHookBudgetStore _store = new() { Defaults = OneSecond };
    private readonly ManualClock _clock = new(A.At(60));

    private async Task<HookBudgetOutcome> Check()
    {
        var result = await new HookBudgetCheck(_files, _store, _clock).Run(CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        _clock.Advance(TimeSpan.FromMinutes(1));
        return result.Value;
    }

    // Writes the session's file as of now, the way a hook's append moves its write time.
    private void Put(string session, string text) => _files.Put(session, text, _clock.GetUtcNow());

    [Fact, Trait("Lane", "unit")]
    public async Task A_hook_that_goes_over_gets_one_notice_naming_the_value_the_budget_and_the_setting()
    {
        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000));

        var outcome = await Check();

        var notice = Assert.Single(outcome.Notices);
        Assert.True(notice.Over);
        Assert.Equal(("s-1", "prompt-sort", HookBudgetKeys.DurationMs, 2000L, 1000L), (notice.Session, notice.Hook, notice.Key, notice.Value, notice.Limit));
        Assert.Contains("hook prompt-sort is over budget in session s-1: p95 2 s > 1 s", notice.Text, StringComparison.Ordinal);
        Assert.Contains("AW_HOOK_BUDGET_PROMPT_SORT_DURATIONMS", notice.Text, StringComparison.Ordinal);
        Assert.Contains("hooks.prompt-sort.durationMs in " + InMemoryHookBudgetStore.BoxPath, notice.Text, StringComparison.Ordinal);
        Assert.Equal(new HookOverFlag("s-1", "prompt-sort", "durationMs 2000 1000\n"), Assert.Single(_store.Flags));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_notice_fires_once_and_not_again_while_the_hook_stays_over()
    {
        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000));
        var first = await Check();

        var unchanged = await Check();
        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000) + HookCostLine.Of("prompt-sort", us: 3_000_000));
        var stillOver = await Check();

        _ = Assert.Single(first.Notices);
        Assert.Empty(unchanged.Notices);
        Assert.Empty(stillOver.Notices);
        var entry = Assert.Single(stillOver.Over);
        Assert.Equal((3000L, first.Over[0].Since), (entry.Value, entry.Since));
        _ = Assert.Single(_store.Flags);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Coming_back_under_the_budget_gives_one_notice_and_removes_the_flag()
    {
        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000));
        _ = await Check();

        _store.Environment["AW_HOOK_BUDGET_PROMPT_SORT_DURATIONMS"] = "5000";
        var back = await Check();
        var after = await Check();

        var notice = Assert.Single(back.Notices);
        Assert.False(notice.Over);
        Assert.Contains("hook prompt-sort is back under budget in session s-1: p95 2 s <= 5 s", notice.Text, StringComparison.Ordinal);
        Assert.Empty(back.Over);
        Assert.Empty(_store.Flags);
        Assert.Empty(after.Notices);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("block-destructive")]
    [InlineData("block-push-main")]
    [InlineData("detect-secrets")]
    [InlineData("listed-in-the-file")]
    public async Task A_hook_that_must_always_run_gets_the_notice_and_never_a_flag(string hook)
    {
        _store.Box = """{"mandatory":["listed-in-the-file"]}""";
        Put("s-1", HookCostLine.Of(hook, us: 2_000_000));

        var outcome = await Check();

        _ = Assert.Single(outcome.Notices);
        Assert.False(Assert.Single(outcome.Over).Flag);
        Assert.Empty(_store.Flags);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hook_seen_to_deny_never_gets_a_flag()
    {
        Put("s-1", HookCostLine.Of("scope-gate", us: 2_000_000, rc: 2) + HookCostLine.Of("scope-gate", us: 2_000_000));

        var outcome = await Check();

        Assert.False(Assert.Single(outcome.Over).Flag);
        Assert.Empty(_store.Flags);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_sessions_are_judged_apart()
    {
        _store.Defaults = """{"default":{"durationMs":1000,"calls":3}}""";
        Put("s-a", HookCostLine.Of("prompt-sort", us: 2_000_000) + HookCostLine.Of("prompt-sort", us: 2_000_000));
        Put("s-b", HookCostLine.Of("prompt-sort", us: 10_000) + HookCostLine.Of("prompt-sort", us: 10_000));

        var outcome = await Check();

        var entry = Assert.Single(outcome.Over);
        Assert.Equal(("s-a", HookBudgetKeys.DurationMs), (entry.Session, entry.Key));
        Assert.Equal("s-a", Assert.Single(_store.Flags).Session);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_stdout_bytes_and_the_calls_have_their_own_budgets()
    {
        _store.Defaults = """{"default":{"outBytes":100,"calls":2}}""";
        Put("s-1", HookCostLine.Of("chatty", us: 1, outBytes: 60) + HookCostLine.Of("chatty", us: 1, outBytes: 60) + HookCostLine.Of("chatty", us: null));

        var outcome = await Check();

        Assert.Equal([(HookBudgetKeys.OutBytes, 120L, 100L), (HookBudgetKeys.Calls, 3L, 2L)], outcome.Over.Select(static e => (e.Key, e.Value, e.Limit)));
        Assert.Equal("outBytes 120 100\ncalls 3 2\n", Assert.Single(_store.Flags).Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_environment_beats_the_box_file_which_beats_the_defaults()
    {
        _store.Defaults = """{"default":{"durationMs":1000},"hooks":{"a":{"durationMs":100}}}""";
        _store.Box = """{"hooks":{"a":{"durationMs":200},"b":{"durationMs":300},"c":{"durationMs":0}}}""";
        _store.Environment["AW_HOOK_BUDGET_B_DURATIONMS"] = "400";
        Put("s-1", HookCostLine.Of("a", us: 9_000_000) + HookCostLine.Of("b", us: 9_000_000) + HookCostLine.Of("c", us: 9_000_000) + HookCostLine.Of("d", us: 9_000_000));

        var outcome = await Check();

        // a: the box file's hook entry; b: the variable; c: 0 in the box file means no budget; d: the defaults' default.
        Assert.Equal([("a", 200L), ("b", 400L), ("d", 1000L)], outcome.Over.Select(static e => (e.Hook, e.Limit)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_calls_with_no_session_are_not_judged()
    {
        Put(HookCostSession.NoSession, HookCostLine.Of("prompt-sort", us: 2_000_000));

        var outcome = await Check();

        Assert.Empty(outcome.Over);
        Assert.Empty(outcome.Notices);
        Assert.Equal(0, _store.Saves);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_whose_file_is_gone_loses_its_entries_and_flag_without_a_notice()
    {
        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000));
        _ = await Check();

        _files.Remove("s-1");
        var outcome = await Check();

        Assert.Empty(outcome.Over);
        Assert.Empty(outcome.Notices);
        Assert.Empty(_store.Flags);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_nothing_recorded_nothing_is_written()
    {
        var outcome = await Check();

        Assert.Empty(outcome.Over);
        Assert.Null(outcome.Line());
        Assert.Equal(0, _store.Saves);
    }
}
