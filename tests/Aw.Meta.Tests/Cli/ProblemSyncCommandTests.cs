using System.Globalization;
using System.Text.Json;
using Aw.Meta.Tests.ProblemSync;

namespace Aw.Meta.Tests.Cli;

// problem-sync and health through the command line, on the real SQLite stores (issue 4664): what the Stop hook reads, and the override count at its cap.
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class ProblemSyncCommandTests : IDisposable
{
    private const string Session = "s-1";
    private readonly CliHarness _cli = new();

    private async Task Guard(int overrides)
    {
        var directory = _cli.File("retry-guard");
        _ = Directory.CreateDirectory(directory);
        var list = Enumerable.Range(1, overrides).Select(static n => n.ToString(CultureInfo.InvariantCulture)).Select(static n => new GuardOverride("h" + n, "2026-10-15T04:00:00Z", "reason " + n));
        await File.WriteAllTextAsync(Path.Combine(directory, Session + ".json"), GuardFiles.Json(Session, [], list), TestContext.Current.CancellationToken);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Health_prints_500_plus_when_more_than_500_overrides_are_kept()
    {
        await Guard(overrides: 501);
        var sync = await _cli.Run("problem-sync", "--session", Session);

        var health = await _cli.Run("health");

        Assert.Equal(0, sync.Exit);
        Assert.Contains("retry guard overrides: 500+ (last: reason 499; reason 500; reason 501)", health.Out, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Health_prints_the_bare_count_below_the_cap()
    {
        await Guard(overrides: 2);
        _ = await _cli.Run("problem-sync", "--session", Session);

        var health = await _cli.Run("health");

        Assert.Contains("retry guard overrides: 2 (last: reason 1; reason 2)", health.Out, StringComparison.Ordinal);
    }

    // The Stop hook removes its .synced marker only after a sync that ran: it tells one by the JSON object on stdout.
    [Fact, Trait("Lane", "integration")]
    public async Task With_json_a_sync_that_ran_prints_one_object_and_a_team_that_cannot_be_told_prints_nothing()
    {
        var ran = await _cli.Run("problem-sync", "--session", Session, "--json");
        Assert.Equal(0, (await _cli.Run("team-init", "--team", "alpha", "--repo", "/r-alpha", "--lanes", "api")).Exit);
        Assert.Equal(0, (await _cli.Run("team-init", "--team", "beta", "--repo", "/r-beta", "--lanes", "api")).Exit);

        var passed = await _cli.Run("problem-sync", "--session", Session, "--json");

        using var document = JsonDocument.Parse(ran.Out);
        Assert.Equal((0, JsonValueKind.Object), (ran.Exit, document.RootElement.ValueKind));
        Assert.StartsWith("{", ran.Out, StringComparison.Ordinal);
        Assert.Equal((0, string.Empty, string.Empty), (passed.Exit, passed.Out, passed.Err));
    }

    public void Dispose() => _cli.Dispose();
}
