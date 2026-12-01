using Aw.Meta.Tests.HookCosts;

namespace Aw.Meta.Tests.Cli;

// `aw-meta hook-costs` over real files: the report, the budget notices (once), the flag files, and the options it refuses.
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class HookCostsCommandTests : IDisposable
{
    private readonly CliHarness _cli = new();

    private void Records()
    {
        _ = Directory.CreateDirectory(_cli.File("hook-costs"));
        File.WriteAllText(Path.Combine(_cli.File("hook-costs"), HookCostFixture.ClaudeSession + ".jsonl"), HookCostFixture.Claude);
        File.WriteAllText(Path.Combine(_cli.File("hook-costs"), HookCostFixture.CodexSession + ".jsonl"), HookCostFixture.Codex);
        File.WriteAllText(Path.Combine(_cli.File("hook-costs"), "_nosid.jsonl"), HookCostFixture.NoSession);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task With_no_records_it_prints_the_empty_report_needs_no_team_and_writes_nothing()
    {
        var result = await _cli.Run("hook-costs");

        Assert.Equal(0, result.Exit);
        Assert.StartsWith("hook costs: 0 records in 0 session files", result.Out, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_cli.File("meta"), "hook-costs")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task It_reports_per_provider_and_hook_and_counts_the_cut_off_line()
    {
        Records();

        var result = await _cli.Run("hook-costs");

        Assert.Equal(0, result.Exit);
        Assert.Contains("hook costs: 12 records in 3 session files; skipped lines: 1 cut off, 0 over 4 KiB, 0 invalid", result.Out, StringComparison.Ordinal);
        Assert.Matches(@"(?m)^claude\s+done-gate\s+2\s+55\.1\s+10002\.3\s+10057\.4\s+0\s+0\s+0\s+0\s+0:2$", result.Out);
        Assert.Matches(@"(?m)^claude\s+trait-check-stop\s+1\s+-\s+-\s+0\.0\s+1\s+0\s+0\s+0\s+0:1$", result.Out);
        Assert.Matches(@"(?m)^codex\s+block-destructive\s+2\s+\S+\s+\S+\s+141\.1\s+0\s+0\s+0\s+88\s+0:1 2:1$", result.Out);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_hook_that_can_deny_over_the_checked_in_budget_gets_its_notice_once_and_no_flag_file()
    {
        Records();

        var first = await _cli.Run("hook-costs");
        var second = await _cli.Run("hook-costs");

        Assert.Contains("NOTICE hook done-gate is over budget in session sess-a1b2c3: p95 10.002 s > 10 s. To change the budget, set AW_HOOK_BUDGET_DONE_GATE_DURATIONMS, or hooks.done-gate.durationMs in " + Path.Combine(_cli.Env("AW_STATE_DIR"), "policy", "hook-budgets.json"), first.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("NOTICE", second.Out, StringComparison.Ordinal);
        Assert.Contains("over budget: session sess-a1b2c3 done-gate durationMs 10002 > 10000 (set AW_HOOK_BUDGET_DONE_GATE_DURATIONMS) [must always run: no flag]", second.Out, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_cli.File("meta"), "hook-costs", "over", "sess-a1b2c3.done-gate")));
        Assert.True(File.Exists(Path.Combine(_cli.File("meta"), "hook-costs", "state.json")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_hook_that_never_denies_gets_a_flag_file_while_it_is_over()
    {
        Records();
        _cli.SetEnv("AW_HOOK_BUDGET_PROMPT_SORT_DURATIONMS", "500");

        var result = await _cli.Run("hook-costs");

        Assert.Contains("over budget: session sess-a1b2c3 prompt-sort durationMs 812 > 500 (set AW_HOOK_BUDGET_PROMPT_SORT_DURATIONMS)", result.Out, StringComparison.Ordinal);
        Assert.Equal("durationMs 812 500\n", await File.ReadAllTextAsync(Path.Combine(_cli.File("meta"), "hook-costs", "over", "sess-a1b2c3.prompt-sort"), TestContext.Current.CancellationToken));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Enforce_skip_in_the_box_file_puts_the_skip_line_in_an_advisory_hooks_flag_and_never_makes_one_for_a_gate()
    {
        // Twenty timed calls of an advisory hook over its checked-in budget (1.5 s), beside the fixture's done-gate, which is over too.
        Records();
        await File.WriteAllTextAsync(Path.Combine(_cli.File("hook-costs"), "sess-tasks.jsonl"), string.Concat(Enumerable.Repeat(HookCostLine.Of("sindri-tasks", us: 2_000_000), 20)), TestContext.Current.CancellationToken);
        _ = Directory.CreateDirectory(_cli.File("policy"));
        await File.WriteAllTextAsync(Path.Combine(_cli.File("policy"), "hook-budgets.json"), """{"hooks":{"sindri-tasks":{"enforce":"skip"},"done-gate":{"enforce":"skip"},"prompt-sort":{"enforce":"skip","durationMs":500}}}""", TestContext.Current.CancellationToken);

        var result = await _cli.Run("hook-costs");

        var over = Path.Combine(_cli.File("meta"), "hook-costs", "over");
        Assert.Contains("NOTICE hook sindri-tasks is over budget in session sess-tasks: p95 2 s > 1.5 s.", result.Out, StringComparison.Ordinal);
        Assert.Contains("The hook is skipped for the rest of this session (hooks.sindri-tasks.enforce is skip)", result.Out, StringComparison.Ordinal);
        Assert.Equal("enforce skip\ndurationMs 2000 1500\n", await File.ReadAllTextAsync(Path.Combine(over, "sess-tasks.sindri-tasks"), TestContext.Current.CancellationToken));
        // prompt-sort is over and set to skip, but it is not advisory: its flag has no skip line. done-gate gets no flag at all.
        Assert.Equal("durationMs 812 500\n", await File.ReadAllTextAsync(Path.Combine(over, "sess-a1b2c3.prompt-sort"), TestContext.Current.CancellationToken));
        Assert.Equal(["sess-a1b2c3.prompt-sort", "sess-tasks.sindri-tasks"], Directory.EnumerateFiles(over).Select(static path => Path.GetFileName(path) ?? string.Empty).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_rows_are_sorted_by_the_total_ms_column_the_table_shows()
    {
        // Item 9 of issue 4630: the table was sorted by a figure it did not print.
        Records();

        var result = await _cli.Run("hook-costs", "--session", HookCostFixture.ClaudeSession);

        var lines = result.Out.Split(Environment.NewLine);
        Assert.Equal("provider hook                      calls     p50 ms     p95 ms   total ms untimed killed      out B      err B  rc", lines[1]);
        Assert.Equal(
            [("done-gate", "10057.4"), ("scope-gate", "4120.6"), ("prompt-sort", "812.0"), ("sindri-tasks", "31.9"), ("trait-check-stop", "0.0")],
            lines.Skip(2).Take(5).Select(static line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Select(static cells => (cells[1], cells[5])));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_hook_the_wrapper_skips_says_so_in_its_over_line_and_in_json()
    {
        // Item 10 of issue 4630: twenty timed calls of an advisory hook over its checked-in budget (1.5 s), set to skip.
        _ = Directory.CreateDirectory(_cli.File("hook-costs"));
        await File.WriteAllTextAsync(Path.Combine(_cli.File("hook-costs"), "sess-tasks.jsonl"), string.Concat(Enumerable.Repeat(HookCostLine.Of("sindri-tasks", us: 2_000_000), 20)), TestContext.Current.CancellationToken);
        _cli.SetEnv("AW_HOOK_BUDGET_SINDRI_TASKS_ENFORCE", "skip");

        var text = await _cli.Run("hook-costs");
        var json = await _cli.Run("hook-costs", "--json");

        Assert.Contains("over budget: session sess-tasks sindri-tasks durationMs 2000 > 1500 (set AW_HOOK_BUDGET_SINDRI_TASKS_DURATIONMS) [skipped: hooks.sindri-tasks.enforce is skip]", text.Out, StringComparison.Ordinal);
        using var document = System.Text.Json.JsonDocument.Parse(json.Out);
        Assert.True(Assert.Single(document.RootElement.GetProperty("over").EnumerateArray().ToList()).GetProperty("skipped").GetBoolean());
        using var state = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(_cli.File("meta"), "hook-costs", "state.json"), TestContext.Current.CancellationToken));
        Assert.True(Assert.Single(state.RootElement.GetProperty("over").EnumerateArray().ToList()).GetProperty("skipped").GetBoolean());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Turning_skip_on_for_a_hook_that_is_already_over_prints_one_notice()
    {
        // Item 11 of issue 4630.
        _ = Directory.CreateDirectory(_cli.File("hook-costs"));
        await File.WriteAllTextAsync(Path.Combine(_cli.File("hook-costs"), "sess-tasks.jsonl"), string.Concat(Enumerable.Repeat(HookCostLine.Of("sindri-tasks", us: 2_000_000), 20)), TestContext.Current.CancellationToken);
        var over = await _cli.Run("hook-costs");

        _cli.SetEnv("AW_HOOK_BUDGET_SINDRI_TASKS_ENFORCE", "skip");
        var turnedOn = await _cli.Run("hook-costs");
        var after = await _cli.Run("hook-costs");

        Assert.DoesNotContain("[skipped", over.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("now skipped", over.Out, StringComparison.Ordinal);
        Assert.Contains("NOTICE hook sindri-tasks is over budget in session sess-tasks and is now skipped for the rest of this session (hooks.sindri-tasks.enforce is skip): p95 2 s > 1.5 s. To run it again, set AW_HOOK_BUDGET_SINDRI_TASKS_ENFORCE=notice or hooks.sindri-tasks.enforce to notice", turnedOn.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("NOTICE", after.Out, StringComparison.Ordinal);
        Assert.Contains("[skipped: hooks.sindri-tasks.enforce is skip]", after.Out, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_hook_whose_flag_file_name_belongs_to_another_session_says_who_holds_it_in_its_over_line_and_json()
    {
        // Session "sess-a" with hook "b.gate" and session "sess-a.b" with hook "gate" both name the file "sess-a.b.gate".
        _ = Directory.CreateDirectory(_cli.File("hook-costs"));
        await File.WriteAllTextAsync(Path.Combine(_cli.File("hook-costs"), "sess-a.jsonl"), HookCostLine.Of("b.gate", us: 2_000_000), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_cli.File("hook-costs"), "sess-a.b.jsonl"), HookCostLine.Of("gate", us: 3_000_000), TestContext.Current.CancellationToken);
        _cli.SetEnv("AW_HOOK_BUDGET_B_GATE_DURATIONMS", "1000");
        _cli.SetEnv("AW_HOOK_BUDGET_GATE_DURATIONMS", "1000");

        var text = await _cli.Run("hook-costs");
        var json = await _cli.Run("hook-costs", "--json");

        Assert.Contains("over budget: session sess-a.b gate durationMs 3000 > 1000 (set AW_HOOK_BUDGET_GATE_DURATIONMS) [no flag: the file name sess-a.b.gate belongs to hook b.gate of session sess-a]", text.Out, StringComparison.Ordinal);
        using var document = System.Text.Json.JsonDocument.Parse(json.Out);
        Assert.Equal("hook b.gate of session sess-a", Assert.Single(document.RootElement.GetProperty("over").EnumerateArray().Select(static e => e.TryGetProperty("flagHeldBy", out var held) ? held.GetString() : null).OfType<string>()));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Json_holds_exactly_the_documented_fields()
    {
        // The field lists of docs/hooks/hook-costs.md "aw-meta hook-costs --json" (item 9 of issue 4630).
        Records();
        _cli.SetEnv("AW_HOOK_BUDGET_PROMPT_SORT_DURATIONMS", "500");

        var result = await _cli.Run("hook-costs", "--json");

        using var document = System.Text.Json.JsonDocument.Parse(result.Out);
        var root = document.RootElement;
        Assert.Equal(["sessions", "records", "skipped", "rows", "over", "notices"], Names(root));
        Assert.Equal(["cutOff", "oversize", "invalid", "total"], Names(root.GetProperty("skipped")));
        Assert.Equal(["provider", "hook", "calls", "unknownTime", "p50Ms", "p95Ms", "totalMs", "outBytes", "errBytes", "rc", "budgetSkips", "watchdogKills"], Names(root.GetProperty("rows")[0]));
        Assert.Equal(["rc", "calls"], Names(root.GetProperty("rows")[0].GetProperty("rc")[0]));
        Assert.Equal(["session", "hook", "key", "value", "limit", "flag", "since", "skipped"], Names(root.GetProperty("over")[0]));
        Assert.Equal(["session", "hook", "key", "over", "value", "limit", "text"], Names(root.GetProperty("notices")[0]));
    }

    private static string[] Names(System.Text.Json.JsonElement element) => [.. element.EnumerateObject().Select(static property => property.Name)];

    [Fact, Trait("Lane", "integration")]
    public async Task Skipped_calls_show_as_skip_in_the_row_and_as_budgetSkips_in_json()
    {
        _ = Directory.CreateDirectory(_cli.File("hook-costs"));
        await File.WriteAllTextAsync(Path.Combine(_cli.File("hook-costs"), "sess-skip.jsonl"), HookCostLine.Of("prompt-sort", us: 812_004) + HookCostLine.Of("prompt-sort", us: 300, skip: true) + HookCostLine.Of("prompt-sort", us: 300, skip: true), TestContext.Current.CancellationToken);

        var text = await _cli.Run("hook-costs");
        var json = await _cli.Run("hook-costs", "--json");

        Assert.Matches(@"(?m)^claude\s+prompt-sort\s+1\s+812\.0\s+812\.0\s+812\.0\s+0\s+0\s+0\s+0\s+0:1 skip:2$", text.Out);
        Assert.Contains("\"budgetSkips\":2", json.Out.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Watchdog_kills_have_their_own_column_json_field_over_line_and_notice_and_stay_out_of_the_p95()
    {
        // The checked-in budgets: done-gate 10 s, 3 kills a session. Four kills at 10.002 s and two calls of 55 ms.
        _ = Directory.CreateDirectory(_cli.File("hook-costs"));
        var kill = HookCostLine.Of("done-gate", us: 10_002_000, wd: true);
        await File.WriteAllTextAsync(Path.Combine(_cli.File("hook-costs"), "sess-wd.jsonl"), HookCostLine.Of("done-gate", us: 55_000) + HookCostLine.Of("done-gate", us: 55_000) + kill + kill + kill + kill, TestContext.Current.CancellationToken);

        var text = await _cli.Run("hook-costs");
        var json = await _cli.Run("hook-costs", "--json");

        Assert.Matches(@"(?m)^provider\s+hook\s+calls\s+p50 ms\s+p95 ms\s+total ms\s+untimed\s+killed\s+out B\s+err B\s+rc$", text.Out);
        Assert.Matches(@"(?m)^claude\s+done-gate\s+6\s+55\.0\s+55\.0\s+40118\.0\s+0\s+4\s+0\s+0\s+0:6$", text.Out);
        Assert.Contains("over budget: session sess-wd done-gate watchdogKills 4 > 3 (set AW_HOOK_BUDGET_DONE_GATE_WATCHDOGKILLS) [must always run: no flag]", text.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("durationMs", text.Out, StringComparison.Ordinal);
        Assert.Contains("NOTICE hook done-gate is over budget in session sess-wd: watchdog kills 4 > 3. To change the budget, set AW_HOOK_BUDGET_DONE_GATE_WATCHDOGKILLS, or hooks.done-gate.watchdogKills in ", text.Out, StringComparison.Ordinal);
        Assert.Contains("\"watchdogKills\":4", json.Out.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_variable_raises_the_budget_and_the_hook_comes_back_with_one_notice()
    {
        Records();
        _ = await _cli.Run("hook-costs");

        _cli.SetEnv("AW_HOOK_BUDGET_DONE_GATE_DURATIONMS", "20000");
        var back = await _cli.Run("hook-costs");

        Assert.Contains("NOTICE hook done-gate is back under budget in session sess-a1b2c3: p95 10.002 s <= 20 s", back.Out, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_cli.File("meta"), "hook-costs", "over", "sess-a1b2c3.done-gate")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Json_has_the_rows_the_skips_and_the_budget_lists()
    {
        Records();

        var result = await _cli.Run("hook-costs", "--session", HookCostFixture.CodexSession, "--top", "1", "--json");

        Assert.Equal(0, result.Exit);
        var compact = result.Out.Replace(" ", string.Empty, StringComparison.Ordinal);
        Assert.Contains("\"sessions\":1", compact, StringComparison.Ordinal);
        Assert.Contains("\"skipped\":{\"cutOff\":1,\"oversize\":0,\"invalid\":0", compact, StringComparison.Ordinal);
        Assert.Contains("\"rows\":[{\"provider\":\"codex\",\"hook\":\"block-destructive\",\"calls\":2,\"unknownTime\":0,", compact, StringComparison.Ordinal);
        Assert.Contains("\"rc\":[{\"rc\":0,\"calls\":1},{\"rc\":2,\"calls\":1}]", compact, StringComparison.Ordinal);
        Assert.Contains("\"notices\":[{\"session\":\"sess-a1b2c3\",\"hook\":\"done-gate\",\"key\":\"durationMs\",\"over\":true,\"value\":10002,\"limit\":10000,", compact, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("--session", "../etc")]
    [InlineData("--since", "yesterday")]
    [InlineData("--top", "0")]
    [InlineData("--top", "many")]
    public async Task A_bad_option_is_a_usage_error(string option, string value)
    {
        var result = await _cli.Run("hook-costs", option, value);

        Assert.Equal(2, result.Exit);
        Assert.Contains("usage: aw-meta hook-costs [--session S] [--since D] [--top N] [--json]", result.Err, StringComparison.Ordinal);
    }

    public void Dispose() => _cli.Dispose();
}
