using Aw.Meta.Tests.HookCosts;

namespace Aw.Meta.Tests.Cli;

// `aw-meta hook-costs` over real files: the report and the options it refuses.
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
        Assert.Matches(@"(?m)^claude\s+done-gate\s+2\s+55\.1\s+10002\.3\s+0\s+0\s+0\s+0:2$", result.Out);
        Assert.Matches(@"(?m)^claude\s+trait-check-stop\s+1\s+-\s+-\s+1\s+0\s+0\s+0:1$", result.Out);
        Assert.Matches(@"(?m)^codex\s+block-destructive\s+2\s+\S+\s+\S+\s+0\s+0\s+88\s+0:1 2:1$", result.Out);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Json_has_the_rows_and_the_skips()
    {
        Records();

        var result = await _cli.Run("hook-costs", "--session", HookCostFixture.CodexSession, "--top", "1", "--json");

        Assert.Equal(0, result.Exit);
        var compact = result.Out.Replace(" ", string.Empty, StringComparison.Ordinal);
        Assert.Contains("\"sessions\":1", compact, StringComparison.Ordinal);
        Assert.Contains("\"skipped\":{\"cutOff\":1,\"oversize\":0,\"invalid\":0", compact, StringComparison.Ordinal);
        Assert.Contains("\"rows\":[{\"provider\":\"codex\",\"hook\":\"block-destructive\",\"calls\":2,\"unknownTime\":0,", compact, StringComparison.Ordinal);
        Assert.Contains("\"rc\":[{\"rc\":0,\"calls\":1},{\"rc\":2,\"calls\":1}]", compact, StringComparison.Ordinal);
        Assert.Contains("\"over\":[],\"notices\":[]", compact, StringComparison.Ordinal);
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
