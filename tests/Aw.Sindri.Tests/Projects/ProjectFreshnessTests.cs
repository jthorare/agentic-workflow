using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Projects.Cards;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Projects;

/// <summary>Projects freshness rows (#2806): code out of text into Code, one row per user-facing source, product grammar and Reconnect.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectFreshnessTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly ProjectPerson _owner = new("linear:user/me", "Jo Smith");

    private static IReadOnlyList<ProjectFreshnessRow> Build(params ProjectSourceFreshness[] sources) =>
        ProjectCards.Build(
            new ProjectPageInputs([], [], new ProjectFactsSnapshot(_owner, [], [], ["ENG"], FirstReadDone: true), sources, LinearConfigured: true),
            _now,
            all: false).Freshness;

    [Fact]
    public void Failing_linear_projects_and_linear_issues_merge_into_one_linear_row_without_the_code_in_text()
    {
        var rows = Build(
            new ProjectSourceFreshness("linear-projects", Usable: false, LastSync: null, LastCode: "SND-CONTEXT-002"),
            new ProjectSourceFreshness("linear", Usable: false, LastSync: null, LastCode: "SND-CONTEXT-002"),
            new ProjectSourceFreshness("github", Usable: true, _now.AddMinutes(-5), LastCode: null));

        Expect.Sequence(["linear", "github"], rows.Select(static r => r.Source));
        var linear = rows[0];
        Expect.Equal((ProjectFreshnessState.Failing, "isn't connected", "SND-CONTEXT-002", true), (linear.State, linear.Text, linear.Code, linear.Reconnect));
        Assert.DoesNotContain("SND-CONTEXT-002", linear.Text, StringComparison.Ordinal);
        Expect.Equal((ProjectFreshnessState.Ok, "synced 5 min ago", false), (rows[1].State, rows[1].Text, rows[1].Reconnect));
        Assert.Null(rows[1].Code);
    }

    [Theory]
    [InlineData("SND-CONTEXT-071")]
    [InlineData("AW-CONNECTORS-002")]
    [InlineData("AW-CONNECTORS-007")]
    public void Refused_token_codes_say_needs_sign_in_and_set_reconnect(string code)
    {
        var row = Assert.Single(Build(new ProjectSourceFreshness("github", Usable: true, _now.AddMinutes(-2), code)));

        Expect.Equal((ProjectFreshnessState.Failing, "needs sign-in", code, true), (row.State, row.Text, row.Code, row.Reconnect));
        Assert.DoesNotContain(code, row.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SND-INDEX-401")]
    [InlineData("AW-CONNECTORS-006")]
    [InlineData("AW-CONNECTORS-010")]
    public void Other_failure_codes_say_sync_failed_without_reconnect(string code)
    {
        var row = Assert.Single(Build(new ProjectSourceFreshness("github", Usable: true, _now.AddMinutes(-2), code)));

        Expect.Equal((ProjectFreshnessState.Failing, "sync failed", code, false), (row.State, row.Text, row.Code, row.Reconnect));
        Assert.DoesNotContain(code, row.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void One_failing_linear_feed_makes_the_merged_linear_row_failing()
    {
        var failedAt = _now.AddHours(-1);
        var rows = Build(
            new ProjectSourceFreshness("linear-projects", Usable: true, _now.AddMinutes(-4), LastCode: null),
            new ProjectSourceFreshness("linear", Usable: true, failedAt, LastCode: "SND-INDEX-401"));

        var row = Assert.Single(rows);
        Expect.Equal(("linear", ProjectFreshnessState.Failing, "sync failed", failedAt, "SND-INDEX-401", false), (row.Source, row.State, row.Text, row.At, row.Code, row.Reconnect));
    }

    [Fact]
    public void One_syncing_linear_feed_makes_the_merged_linear_row_syncing()
    {
        var syncedAt = _now.AddMinutes(-4);
        var rows = Build(
            new ProjectSourceFreshness("linear-projects", Usable: true, syncedAt, LastCode: null),
            new ProjectSourceFreshness("linear", Usable: false, LastSync: null, LastCode: null));

        var row = Assert.Single(rows);
        Expect.Equal(("linear", ProjectFreshnessState.Syncing, "still syncing", syncedAt, false), (row.Source, row.State, row.Text, row.At, row.Reconnect));
        Assert.Null(row.Code);
    }

    [Fact]
    public void Synced_linear_feeds_merge_into_one_linear_row_with_the_newest_sync()
    {
        var rows = Build(
            new ProjectSourceFreshness("linear", Usable: true, _now.AddMinutes(-59), LastCode: null),
            new ProjectSourceFreshness("linear-projects", Usable: true, _now.AddMinutes(-4), LastCode: null));

        var row = Assert.Single(rows);
        Expect.Equal(("linear", ProjectFreshnessState.Ok, "synced 4 min ago", _now.AddMinutes(-4)), (row.Source, row.State, row.Text, row.At));
    }

    [Fact]
    public void Context_failure_row_carries_its_error_code_apart_from_the_text()
    {
        var error = SindriErrors.ProjectFactsUnavailable.With("context is down");
        var rows = ProjectCards.Build(
            new ProjectPageInputs([], [], error, Results.Success<IReadOnlyList<ProjectSourceFreshness>>([]), LinearConfigured: true),
            _now,
            all: false).Freshness;

        var row = Assert.Single(rows);
        Expect.Equal(("context", ProjectFreshnessState.Failing, "context is down", SindriErrors.ProjectFactsUnavailable.Code, false), (row.Source, row.State, row.Text, row.Code, row.Reconnect));
    }
}
