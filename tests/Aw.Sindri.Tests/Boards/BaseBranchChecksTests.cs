using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Which commit of a base branch answers for a check (issue 6950).</summary>
[Lane(TestLane.Unit)]
public sealed class BaseBranchChecksTests
{
    private static readonly HashSet<string> _build = new(StringComparer.Ordinal) { "build" };

    [Theory]
    [InlineData("tip:failure", "tip")]
    [InlineData("tip: | old:failure", "old")]
    [InlineData("tip:cancelled | old:failure", "old")]
    [InlineData("tip:pending | old:failure", "old")]
    [InlineData("tip:success | old:failure", null)]
    [InlineData("tip:skipped | old:failure", null)]
    [InlineData("tip:failure | old:success", "tip")]
    [InlineData("tip:pending | old:", null)]
    [InlineData("", null)]
    public void The_newest_finished_run_answers(string branch, string? answer) => Assert.Equal(answer, BaseBranchChecks.FailsToo(Commits(branch), _build));

    // why: a check that was run again leaves its old run on the commit, and the read drops none
    [Theory]
    [InlineData("failure", "success", null)]
    [InlineData("success", "failure", "tip")]
    [InlineData("failure", "pending", null)]
    public void Only_the_newest_run_of_a_name_and_app_counts(string first, string again, string? answer)
    {
        BranchCommitChecks tip = new("tip", [Run("tip", first, "ci", 1), Run("tip", again, "ci", again == "pending" ? null : 2)]);

        Assert.Equal(answer, BaseBranchChecks.FailsToo([tip], _build));
    }

    [Fact]
    public void A_failed_run_of_another_app_still_counts()
    {
        BranchCommitChecks tip = new("tip", [Run("tip", "failure", "ci", 1), Run("tip", "success", "other", 2)]);

        Assert.Equal("tip", BaseBranchChecks.FailsToo([tip], _build));
    }

    // why: with checks that were not read nothing is known, and one line too many beats a red check nobody hears of
    [Fact]
    public void A_commit_with_more_checks_than_were_read_ends_the_search()
    {
        BranchCommitChecks tip = new("tip", [Run("tip", "failure", "ci", 1)], Truncated: true);
        BranchCommitChecks old = new("old", [Run("old", "failure", "ci", 1)]);

        Assert.Null(BaseBranchChecks.FailsToo([tip, old], _build));
    }

    [Fact]
    public void Every_failed_check_needs_its_answer_and_the_newest_commit_used_is_named()
    {
        HashSet<string> both = new(StringComparer.Ordinal) { "build", "test" };
        BranchCommitChecks tip = new("tip", [Run("tip", "failure", "ci", 1)]);
        BranchCommitChecks old = new("old", [new PullCheckRun("test", "ci", "failure", "old")]);

        Assert.Equal("tip", BaseBranchChecks.FailsToo([tip, old], both));
        Assert.Null(BaseBranchChecks.FailsToo([tip], both));
    }

    // "sha:conclusion | sha:conclusion", newest first; a commit with no conclusion has no checks
    private static BranchCommitChecks[] Commits(string branch) =>
        [.. branch.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(static commit => commit.Split(':'))
            .Select(static parts => new BranchCommitChecks(parts[0], parts[1].Length == 0 ? [] : [Run(parts[0], parts[1], "ci", 1)]))];

    private static PullCheckRun Run(string sha, string conclusion, string app, int? minute) =>
        new("build", app, conclusion, sha, minute is { } m ? new DateTimeOffset(2026, 10, 1, 9, m, 0, TimeSpan.Zero) : null);
}
