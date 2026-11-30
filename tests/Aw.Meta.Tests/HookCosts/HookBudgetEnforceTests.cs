using System.Text.Json;
using Aw.Meta.Core.HookCosts;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.HookCosts;

// The opt-in skip (issue 4256, PR 4): a hook's `enforce` setting is "notice" unless a source says "skip". Only then, and only for
// a hook the checked-in file lists as advisory, the over flag's first line is "enforce skip", the line the hooks' wrapper reads.
// A hook that must always run never gets a flag, whatever a file or a variable says.
public sealed class HookBudgetEnforceTests
{
    private const string SkipLine = "enforce skip\n";
    private const string Budget = "durationMs 2000 1000\n";
    private const string Defaults = """{"default":{"durationMs":1000},"advisory":["prompt-sort","sindri-tasks"],"mandatory":["done-gate"]}""";

    private readonly InMemoryHookCostFiles _files = new();
    private readonly InMemoryHookBudgetStore _store = new() { Defaults = Defaults };
    private readonly ManualClock _clock = new(A.At(60));

    public static TheoryData<string> CheckedInMandatory()
    {
        using var document = JsonDocument.Parse(CheckedInBudgets.Text());
        return [.. document.RootElement.GetProperty("mandatory").EnumerateArray().Select(static name => name.GetString() ?? string.Empty)];
    }

    // Timed calls of two seconds each, over the one-second budget.
    private static string Calls(string hook, int count) => string.Concat(Enumerable.Repeat(HookCostLine.Of(hook, us: 2_000_000), count));

    private async Task<HookBudgetOutcome> Check(string hook = "prompt-sort", int calls = 20)
    {
        _files.Put("s-1", Calls(hook, calls), _clock.GetUtcNow());
        var result = await new HookBudgetCheck(_files, _store, _clock).Run(CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        _clock.Advance(TimeSpan.FromMinutes(1));
        return result.Value;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_no_enforce_setting_the_flag_has_no_skip_line()
    {
        _ = await Check();

        Assert.Equal(Budget, Assert.Single(_store.Flags).Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Skip_in_the_box_file_puts_the_skip_line_first_in_the_flag()
    {
        _store.Box = """{"hooks":{"prompt-sort":{"enforce":"skip"}}}""";

        _ = await Check();

        Assert.Equal(SkipLine + Budget, Assert.Single(_store.Flags).Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Under_twenty_timed_calls_the_flag_has_no_skip_line_and_the_notice_does_not_say_skipped()
    {
        // Under 20 calls the p95 is the slowest call: one slow call must not switch a hook off for the session.
        _store.Box = """{"hooks":{"prompt-sort":{"enforce":"skip"}}}""";

        var outcome = await Check(calls: 19);

        Assert.Equal(Budget, Assert.Single(_store.Flags).Text);
        var notice = Assert.Single(outcome.Notices);
        Assert.True(notice.Over);
        Assert.DoesNotContain("skipped", notice.Text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_twentieth_timed_call_brings_the_skip_line_without_a_second_notice()
    {
        _store.Box = """{"hooks":{"prompt-sort":{"enforce":"skip"}}}""";
        _ = await Check(calls: 19);

        var twentieth = await Check(calls: 20);

        Assert.Empty(twentieth.Notices);
        Assert.Equal(SkipLine + Budget, Assert.Single(_store.Flags).Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Untimed_and_skipped_calls_do_not_count_toward_the_twenty()
    {
        _store.Box = """{"hooks":{"prompt-sort":{"enforce":"skip"}}}""";
        _files.Put("s-1", Calls("prompt-sort", 19) + HookCostLine.Of("prompt-sort", us: null) + HookCostLine.Of("prompt-sort", us: 300, skip: true), _clock.GetUtcNow());

        var result = await new HookBudgetCheck(_files, _store, _clock).Run(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(Budget, Assert.Single(_store.Flags).Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Skip_in_the_defaults_hook_entry_counts_when_the_box_file_is_silent()
    {
        _store.Defaults = """{"default":{"durationMs":1000},"hooks":{"prompt-sort":{"enforce":"skip"}},"advisory":["prompt-sort"]}""";
        _store.Box = """{"hooks":{"prompt-sort":{"durationMs":1000}}}""";

        _ = await Check();

        Assert.Equal(SkipLine + Budget, Assert.Single(_store.Flags).Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_variable_beats_the_box_file_both_ways()
    {
        _store.Box = """{"hooks":{"prompt-sort":{"enforce":"skip"},"sindri-tasks":{"enforce":"notice"}}}""";
        _store.Environment["AW_HOOK_BUDGET_PROMPT_SORT_ENFORCE"] = "notice";
        _store.Environment["AW_HOOK_BUDGET_SINDRI_TASKS_ENFORCE"] = "skip";
        _files.Put("s-2", Calls("sindri-tasks", 20), _clock.GetUtcNow());

        _ = await Check();

        Assert.Equal([("s-1", "prompt-sort", Budget), ("s-2", "sindri-tasks", SkipLine + Budget)], _store.Flags.Select(static f => (f.Session, f.Hook, f.Text)).Order());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("\"SKIP\"")]
    [InlineData("\"yes\"")]
    [InlineData("true")]
    [InlineData("1")]
    public async Task A_value_that_is_neither_skip_nor_notice_counts_as_not_set(string value)
    {
        _store.Box = """{"hooks":{"prompt-sort":{"enforce":""" + value + "}}}";
        _store.Environment["AW_HOOK_BUDGET_PROMPT_SORT_ENFORCE"] = "on";

        _ = await Check();

        Assert.Equal(Budget, Assert.Single(_store.Flags).Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Skip_under_default_is_not_a_setting_only_a_hook_entry_is()
    {
        _store.Box = """{"default":{"enforce":"skip"}}""";

        _ = await Check();

        Assert.Equal(Budget, Assert.Single(_store.Flags).Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Turning_skip_off_rewrites_the_flag_without_the_skip_line_on_the_next_check()
    {
        _store.Box = """{"hooks":{"prompt-sort":{"enforce":"skip"}}}""";
        _ = await Check();

        _store.Box = """{"hooks":{"prompt-sort":{"enforce":"notice"}}}""";
        var after = await Check();

        Assert.Empty(after.Notices);
        Assert.Equal(Budget, Assert.Single(_store.Flags).Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hook_the_checked_in_file_does_not_list_as_advisory_never_gets_the_skip_line()
    {
        // The box file can't make a hook advisory: only the checked-in list counts.
        _store.Box = """{"hooks":{"trait-check-edit":{"enforce":"skip"}},"advisory":["trait-check-edit"]}""";
        _store.Environment["AW_HOOK_BUDGET_TRAIT_CHECK_EDIT_ENFORCE"] = "skip";

        _ = await Check("trait-check-edit");

        Assert.Equal(Budget, Assert.Single(_store.Flags).Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_advisory_hook_seen_to_deny_in_the_session_gets_no_flag_even_with_skip()
    {
        _store.Box = """{"hooks":{"prompt-sort":{"enforce":"skip"}}}""";
        _files.Put("s-1", HookCostLine.Of("prompt-sort", us: 2_000_000, rc: 2), _clock.GetUtcNow());

        var result = await new HookBudgetCheck(_files, _store, _clock).Run(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(_store.Flags);
    }

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(CheckedInMandatory))]
    public async Task A_hook_on_the_checked_in_mandatory_list_gets_no_flag_whatever_a_file_or_a_variable_says(string hook)
    {
        _store.Defaults = CheckedInBudgets.Text();
        _store.Box = """{"default":{"durationMs":1000},"hooks":{"HOOK":{"enforce":"skip","durationMs":1}},"advisory":["HOOK"],"mandatory":[]}""".Replace("HOOK", hook, StringComparison.Ordinal);
        _store.Environment[HookBudgetKeys.Variable(hook, "enforce")] = "skip";

        var outcome = await Check(hook);

        Assert.False(Assert.Single(outcome.Over).Flag);
        Assert.Empty(_store.Flags);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_checked_in_file_turns_skip_on_for_no_hook_and_lists_no_mandatory_hook_as_advisory()
    {
        using var document = JsonDocument.Parse(CheckedInBudgets.Text());
        var root = document.RootElement;
        string[] advisory = [.. root.GetProperty("advisory").EnumerateArray().Select(static name => name.GetString() ?? string.Empty)];
        string[] mandatory = [.. root.GetProperty("mandatory").EnumerateArray().Select(static name => name.GetString() ?? string.Empty)];

        // prompt-sort is not on it: the judge writes the session's sort file for it, and done-gate reads that file.
        Assert.Equal(["judge-health", "sindri-nudge", "sindri-tasks"], advisory.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Empty(advisory.Intersect(mandatory, StringComparer.Ordinal));
        Assert.DoesNotContain(root.GetProperty("hooks").EnumerateObject(), static hook => hook.Value.TryGetProperty("enforce", out _));
        Assert.False(root.GetProperty("default").TryGetProperty("enforce", out _));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Going_over_with_skip_on_says_so_in_the_notice()
    {
        _store.Box = """{"hooks":{"prompt-sort":{"enforce":"skip"}}}""";

        var outcome = await Check();

        Assert.Contains("The hook is skipped for the rest of this session (hooks.prompt-sort.enforce is skip)", Assert.Single(outcome.Notices).Text, StringComparison.Ordinal);
    }
}
