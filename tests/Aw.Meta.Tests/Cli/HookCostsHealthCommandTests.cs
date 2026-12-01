using Aw.Meta.Tests.HookCosts;

namespace Aw.Meta.Tests.Cli;

// The `hooks:` line of `aw-meta health` over real files (item 9 of issue 4630). The hook cost records and the budget check's
// state are the box's, not a team's: every team's health shows the same line, and nothing is kept under a team's folder.
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class HookCostsHealthCommandTests : IDisposable
{
    private const string DoneGateOver = "hooks: 1 over budget (done-gate p95 10.002 s > 10 s, set AW_HOOK_BUDGET_DONE_GATE_DURATIONMS)";

    private readonly CliHarness _cli = new();

    private string Meta(params string[] parts) => Path.Combine([_cli.File("meta"), .. parts]);

    private void Records()
    {
        _ = Directory.CreateDirectory(_cli.File("hook-costs"));
        File.WriteAllText(Path.Combine(_cli.File("hook-costs"), HookCostFixture.ClaudeSession + ".jsonl"), HookCostFixture.Claude);
        File.WriteAllText(Path.Combine(_cli.File("hook-costs"), HookCostFixture.CodexSession + ".jsonl"), HookCostFixture.Codex);
    }

    private async Task Init(string team) =>
        Assert.Equal(0, (await _cli.Run("team-init", "--team", team, "--repo", "/r-" + team, "--lanes", "api")).Exit);

    private static string[] Lines(CliResult result) => result.Out.Split(Environment.NewLine);

    [Fact, Trait("Lane", "integration")]
    public async Task With_no_hook_over_a_budget_health_prints_no_hooks_line()
    {
        _ = Directory.CreateDirectory(_cli.File("hook-costs"));
        await File.WriteAllTextAsync(Path.Combine(_cli.File("hook-costs"), "sess-ok.jsonl"), HookCostLine.Of("done-gate", us: 55_087), TestContext.Current.CancellationToken);

        var health = await _cli.Run("health");

        Assert.DoesNotContain(Lines(health), static line => line.StartsWith("hooks:", StringComparison.Ordinal));
        Assert.Contains(Lines(health), static line => string.Equals(line, "HEALTH OK", StringComparison.Ordinal) || string.Equals(line, "HEALTH ATTENTION", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_hook_over_its_budget_gets_one_hooks_line_on_every_health_run_and_in_json()
    {
        Records();

        var first = await _cli.Run("health");
        var second = await _cli.Run("health");
        var json = await _cli.Run("health", "--json");

        Assert.Contains(DoneGateOver, Lines(first), StringComparer.Ordinal);
        Assert.Contains(DoneGateOver, Lines(second), StringComparer.Ordinal);
        using var document = System.Text.Json.JsonDocument.Parse(json.Out);
        Assert.Equal(DoneGateOver["hooks: ".Length..], document.RootElement.GetProperty("hookCosts").GetString());
        Assert.True(File.Exists(Meta("hook-costs", "state.json")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_skipped_hook_says_skipped_in_the_hooks_line()
    {
        _ = Directory.CreateDirectory(_cli.File("hook-costs"));
        await File.WriteAllTextAsync(Path.Combine(_cli.File("hook-costs"), "sess-tasks.jsonl"), string.Concat(Enumerable.Repeat(HookCostLine.Of("sindri-tasks", us: 2_000_000), 20)), TestContext.Current.CancellationToken);
        _cli.SetEnv("AW_HOOK_BUDGET_SINDRI_TASKS_ENFORCE", "skip");

        var health = await _cli.Run("health");

        Assert.Contains("hooks: 1 over budget (sindri-tasks p95 2 s > 1.5 s, skipped, set AW_HOOK_BUDGET_SINDRI_TASKS_DURATIONMS)", Lines(health), StringComparer.Ordinal);
        Assert.Equal("enforce skip\ndurationMs 2000 1500\n", await File.ReadAllTextAsync(Meta("hook-costs", "over", "sess-tasks.sindri-tasks"), TestContext.Current.CancellationToken));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task With_several_teams_every_teams_health_shows_the_line_and_the_state_is_kept_once_for_the_box()
    {
        await Init("alpha");
        await Init("beta");
        Records();

        var costs = await _cli.Run("hook-costs");
        var alpha = await _cli.Run("--team", "alpha", "health");
        var beta = await _cli.Run("--team", "beta", "health");
        var again = await _cli.Run("hook-costs");

        // hook-costs needs no team; the one notice is printed by the first run on the box, whichever team runs next.
        Assert.Equal(0, costs.Exit);
        Assert.Contains("NOTICE hook done-gate is over budget in session sess-a1b2c3", costs.Out, StringComparison.Ordinal);
        Assert.Contains(DoneGateOver, Lines(alpha), StringComparer.Ordinal);
        Assert.Contains(DoneGateOver, Lines(beta), StringComparer.Ordinal);
        Assert.DoesNotContain("NOTICE", again.Out, StringComparison.Ordinal);
        Assert.True(File.Exists(Meta("hook-costs", "state.json")));
        Assert.False(Directory.Exists(Meta("teams", "alpha", "hook-costs")));
        Assert.False(Directory.Exists(Meta("teams", "beta", "hook-costs")));
    }

    public void Dispose() => _cli.Dispose();
}
