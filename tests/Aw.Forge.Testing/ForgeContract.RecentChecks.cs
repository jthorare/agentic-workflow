using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;
using Xunit;

namespace Aw.Forge.Testing;

public abstract partial class ForgeContract
{
    /// <summary>A branch's commits come newest first, each with its checks and whether the list of checks was cut.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_branchs_commits_come_newest_first_with_their_checks()
    {
        var run = Create();
        CommitChecks tip = new(Sha('b'), [], Truncated: true);
        CommitChecks below = new(Sha('a'), [new CheckRun("build", "ci", "failure", Sha('a'), new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero))]);
        _ = Expect.Ok(run.Seed!.SeedHistory(new SeedHistoryRequest(run.Repo, "release/1", [tip, below])), "SeedHistory");

        var commits = Expect.Ok(await run.Forge.RecentChecks(run.Repo, "release/1", Ct), "RecentChecks");

        Expect.That(commits.Select(c => c.Sha).SequenceEqual([tip.Sha, below.Sha], StringComparer.Ordinal), "newest first");
        Expect.That(commits[0].Truncated && commits[0].Runs.Count == 0 && !commits[1].Truncated, "a cut list is named");
        Expect.That(commits[1].Runs.SequenceEqual(below.Runs), "the checks as they are");
    }

    /// <summary>A long branch is read up to the limit, the newest commits first.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_long_branch_is_read_up_to_the_limit()
    {
        var run = Create();
        CommitChecks[] history = [.. Enumerable.Range(0, ForgeLimits.RecentCommits + 3).Select(i => new CommitChecks(i.ToString("d40", System.Globalization.CultureInfo.InvariantCulture), []))];
        _ = Expect.Ok(run.Seed!.SeedHistory(new SeedHistoryRequest(run.Repo, "main", history)), "SeedHistory");

        var commits = Expect.Ok(await run.Forge.RecentChecks(run.Repo, "main", Ct), "RecentChecks");

        Expect.That(commits.Select(c => c.Sha).SequenceEqual(history.Take(ForgeLimits.RecentCommits).Select(c => c.Sha), StringComparer.Ordinal), "the newest ones");
    }
}
