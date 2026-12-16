using System.Globalization;
using System.Text.Json;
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
    [InlineData("block-worktree-add")]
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

    // Item 1 of issue 4630: health runs the check every time, so a session that is over is not read again while its file and
    // its budgets stay as they were. The result is the one a full read gives.
    [Fact, Trait("Lane", "unit")]
    public async Task An_over_session_whose_file_did_not_change_is_not_read_again()
    {
        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000));
        _clock.Advance(TimeSpan.FromMinutes(1));
        var first = await Check();
        var reads = _files.Reads;

        var second = await Check();
        var third = await Check();

        Assert.Equal(1, reads);
        Assert.Equal(1, _files.Reads);
        Assert.Equal(first.Over, second.Over);
        Assert.Equal(first.Over, third.Over);
        Assert.Empty(second.Notices);
        Assert.Equal(new HookOverFlag("s-1", "prompt-sort", "durationMs 2000 1000\n"), Assert.Single(_store.Flags));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_file_that_grew_is_read_again_even_when_its_write_time_is_old()
    {
        var written = _clock.GetUtcNow();
        _files.Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000), written);
        _clock.Advance(TimeSpan.FromMinutes(1));
        _ = await Check();

        // A copied or restored file can keep an old write time: the size alone says it changed.
        _files.Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000) + HookCostLine.Of("prompt-sort", us: 3_000_000), written);
        var grown = await Check();

        Assert.Equal(2, _files.Reads);
        Assert.Equal(3000L, Assert.Single(grown.Over).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_budget_for_another_hook_of_an_unchanged_over_session_shows_at_once()
    {
        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000) + HookCostLine.Of("quiet", us: 10_000) + HookCostLine.Of("quiet", us: 10_000));
        _clock.Advance(TimeSpan.FromMinutes(1));
        _ = await Check();
        _ = await Check();

        _store.Environment["AW_HOOK_BUDGET_QUIET_CALLS"] = "1";
        var changed = await Check();
        var after = await Check();

        Assert.Equal(2, _files.Reads);
        Assert.StartsWith("hook quiet is over budget in session s-1: calls 2 > 1.", Assert.Single(changed.Notices).Text, StringComparison.Ordinal);
        Assert.Equal([("prompt-sort", HookBudgetKeys.DurationMs), ("quiet", HookBudgetKeys.Calls)], changed.Over.Select(static e => (e.Hook, e.Key)));
        Assert.Empty(after.Notices);
        Assert.Equal(changed.Over, after.Over);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_changed_box_file_reads_an_unchanged_over_session_again()
    {
        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000));
        _clock.Advance(TimeSpan.FromMinutes(1));
        _ = await Check();

        _store.Box = """{"default":{"durationMs":5000}}""";
        var back = await Check();

        Assert.Equal(2, _files.Reads);
        Assert.False(Assert.Single(back.Notices).Over);
        Assert.Empty(back.Over);
        Assert.Empty(_store.Flags);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_that_is_not_read_keeps_its_entries_and_flag_when_another_session_is_judged()
    {
        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000));
        _clock.Advance(TimeSpan.FromMinutes(1));
        var first = await Check();

        Put("s-2", HookCostLine.Of("done-gate", us: 3_000_000));
        var second = await Check();

        Assert.Equal(2, _files.Reads);
        Assert.Equal("s-2", Assert.Single(second.Notices).Session);
        Assert.Equal([first.Over[0], second.Over[1]], second.Over);
        Assert.Equal(["s-1", "s-2"], _store.Flags.Select(static f => f.Session), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_state_file_that_holds_no_file_sizes_still_loads_and_the_over_session_is_read_once_more()
    {
        // state.json as aw-meta wrote it before it kept each over session's file size: version 1, no "sessions", no "skipped".
        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000));
        _clock.Advance(TimeSpan.FromMinutes(1));
        var since = A.At(30).ToString("O", CultureInfo.InvariantCulture);
        var at = _clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture);
        _ = await _store.Save($$"""{"version":1,"checkedAt":"{{at}}","over":[{"session":"s-1","hook":"prompt-sort","key":"durationMs","value":2000,"limit":1000,"flag":true,"since":"{{since}}"}]}""", [], CancellationToken.None);

        var loaded = await Check();
        var again = await Check();

        Assert.Equal(1, _files.Reads);
        Assert.Empty(loaded.Notices);
        var entry = Assert.Single(loaded.Over);
        Assert.Equal((A.At(30), false), (entry.Since, entry.Skipped));
        Assert.Equal(loaded.Over, again.Over);
        _ = Assert.Single(_store.Flags);
    }

    // Item 19 of issue 4630: session "sess-a" with hook "b.gate" and session "sess-a.b" with hook "gate" both name the flag file
    // "sess-a.b.gate". One file can hold one of them, so the state says which one has it.
    [Fact, Trait("Lane", "unit")]
    public async Task Of_two_hooks_whose_flags_share_a_file_name_the_second_has_no_flag_in_the_state_and_its_notice_says_so()
    {
        Put("sess-a", HookCostLine.Of("b.gate", us: 2_000_000));
        Put("sess-a.b", HookCostLine.Of("gate", us: 3_000_000));
        _clock.Advance(TimeSpan.FromMinutes(1));

        var outcome = await Check();
        var again = await Check();

        Assert.Equal([("sess-a", "b.gate", true), ("sess-a.b", "gate", false)], outcome.Over.Select(static e => (e.Session, e.Hook, e.Flag)));
        Assert.Equal(new HookOverFlag("sess-a", "b.gate", "durationMs 2000 1000\n"), Assert.Single(_store.Flags));
        Assert.Equal(2, outcome.Notices.Count);
        Assert.DoesNotContain("no flag file", outcome.Notices[0].Text, StringComparison.Ordinal);
        Assert.EndsWith(". It gets no flag file: the name sess-a.b.gate is taken by hook b.gate of session sess-a", outcome.Notices[1].Text, StringComparison.Ordinal);
        Assert.Empty(again.Notices);
        Assert.Equal(outcome.Over, again.Over);
    }

    // Item 2 of the leftovers of issue 4630: the loser says who holds the name, in the entry and in the state file.
    [Fact, Trait("Lane", "unit")]
    public async Task The_hook_with_no_flag_for_a_taken_name_says_who_holds_it_in_the_entry_and_the_state()
    {
        Put("sess-a", HookCostLine.Of("b.gate", us: 2_000_000));
        Put("sess-a.b", HookCostLine.Of("gate", us: 3_000_000));
        _clock.Advance(TimeSpan.FromMinutes(1));

        var outcome = await Check();

        Assert.Equal([null, "hook b.gate of session sess-a"], [.. outcome.Over.Select(static e => e.FlagHeldBy)], StringComparer.Ordinal);
        using var state = JsonDocument.Parse(_store.Kept ?? string.Empty);
        var entries = state.RootElement.GetProperty("over").EnumerateArray().ToList();
        Assert.False(entries[0].TryGetProperty("flagHeldBy", out _));
        Assert.Equal("hook b.gate of session sess-a", entries[1].GetProperty("flagHeldBy").GetString());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hook_that_had_a_flag_and_has_none_now_gets_one_notice()
    {
        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000));
        _ = await Check();

        Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000) + HookCostLine.Of("prompt-sort", us: 100, rc: 2));
        var lost = await Check();
        var after = await Check();

        Assert.False(Assert.Single(lost.Over).Flag);
        var notice = Assert.Single(lost.Notices);
        Assert.Equal("hook prompt-sort in session s-1 no longer gets a flag file: the hook must always run", notice.Text);
        Assert.Empty(_store.Flags);
        Assert.Empty(after.Notices);
    }

    // Item 3 of the leftovers of issue 4630: the owner of a shared file name keeps it while it stays over, even when a later session sorts first.
    [Fact, Trait("Lane", "unit")]
    public async Task The_owner_of_a_shared_flag_name_keeps_it_when_a_later_session_that_sorts_first_goes_over()
    {
        Put("a.b", HookCostLine.Of("c", us: 2_000_000));
        var first = await Check();

        Put("a", HookCostLine.Of("b.c", us: 3_000_000));
        var second = await Check();
        var again = await Check();

        Assert.True(Assert.Single(first.Over).Flag);
        Assert.Equal([("a", "b.c", false), ("a.b", "c", true)], second.Over.Select(static e => (e.Session, e.Hook, e.Flag)).Order());
        Assert.Equal(new HookOverFlag("a.b", "c", "durationMs 2000 1000\n"), Assert.Single(_store.Flags));
        Assert.Equal("hook c of session a.b", Assert.Single(second.Over, static e => !e.Flag).FlagHeldBy);
        Assert.Empty(again.Notices);
        // The entries are the same from one check to the next; their order is not part of the contract.
        Assert.Equal(second.Over.OrderBy(static e => e.Session, StringComparer.Ordinal), again.Over.OrderBy(static e => e.Session, StringComparer.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_hook_that_had_no_flag_gets_it_when_the_file_name_is_free_again()
    {
        Put("sess-a", HookCostLine.Of("b.gate", us: 2_000_000));
        Put("sess-a.b", HookCostLine.Of("gate", us: 3_000_000));
        _clock.Advance(TimeSpan.FromMinutes(1));
        _ = await Check();

        _files.Remove("sess-a");
        var freed = await Check();

        Assert.Empty(freed.Notices);
        Assert.True(Assert.Single(freed.Over).Flag);
        Assert.Equal(new HookOverFlag("sess-a.b", "gate", "durationMs 3000 1000\n"), Assert.Single(_store.Flags));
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
