using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Context.Tests.Linear;

/// <summary>Read-only Linear project milestone reads over the stateful fake Linear (issue 6110).</summary>
[Trait("Lane", "integration")]
public sealed class LinearMilestoneReadsTests : IAsyncLifetime
{
    private LinearHubWorld _world = null!;
    private ILinearMilestoneReads _reads = null!;
    private LinearSettings _settings = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _world = await LinearHubWorld.Start(seed => seed
            .Team("ENG").Team("WEB")
            .ProjectForTeams("Checkout", "ENG")
            .ProjectForTeams("Infra", "WEB")
            .Issue("ENG", "S1: Schema", new FakeLinearIssueSeed { State = "Done", Project = "Checkout" })
            .Issue("ENG", "S2: Service", new FakeLinearIssueSeed { State = "In Progress", Project = "Checkout" })
            .Issue("WEB", "S1: Keys", new FakeLinearIssueSeed { State = "Todo", Project = "Infra" })
            .ProjectMilestone("Checkout", "Ship checkout", "2026-04-15", ["ENG-1", "ENG-2"])
            .ProjectMilestone("Infra", "Rotate keys", "2026-05-01", ["WEB-1"])
            .ProjectForTeams("Shared", "ENG", "WEB")
            .Issue("ENG", "S1: Ours", new FakeLinearIssueSeed { State = "Todo", Project = "Shared" })
            .Issue("WEB", "S2: Theirs", new FakeLinearIssueSeed { State = "Todo", Project = "Shared" })
            .ProjectMilestone("Shared", "Both teams", targetDate: null, ["ENG-3", "WEB-2"])
            .ProjectMilestone("Shared", "Very long", targetDate: null, [.. Enumerable.Repeat("ENG-3", 51)]));
        _reads = _world.Provider.GetRequiredService<ILinearMilestoneReads>();
        _settings = LinearSettings.Create(_world.Linear.Url.ToString(), "env:" + LinearHubWorld.KeyName, ["ENG"]).Value;
    }

    public ValueTask DisposeAsync() => _world.DisposeAsync();

    [Fact]
    public async Task A_milestone_is_read_with_its_project_target_date_and_issues_without_writing_to_Linear()
    {
        var id = ExternalId.From(_world.Linear.ProjectMilestoneId("Ship checkout"));

        var read = await _reads.Milestone(_settings, id, Ct);

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : "");
        var view = Assert.IsType<LinearMilestoneView>(read.Value);
        Assert.Equal((id, "Ship checkout", "Checkout", "2026-04-15"), (view.Id, view.Name, view.ProjectName, view.TargetDate));
        Assert.NotNull(view.ProjectUrl);
        Assert.Equal(["ENG-1", "ENG-2"], view.Issues.Select(static i => i.Key.ToString()), StringComparer.Ordinal);
        Assert.Equal(["Done", "In Progress"], view.Issues.Select(static i => i.StateName), StringComparer.Ordinal);
        Assert.Equal(["completed", "started"], view.Issues.Select(static i => i.StateType), StringComparer.Ordinal);
        Assert.All(_world.Linear.RequestBodies, static body => Assert.DoesNotContain("mutation", body, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_missing_milestone_returns_null()
    {
        var read = await _reads.Milestone(_settings, ExternalId.From("99999999-9999-4999-8999-999999999999"), Ct);

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : "");
        Assert.Null(read.Value);
    }

    [Fact]
    public async Task A_milestone_of_a_project_outside_the_profile_teams_returns_null()
    {
        var id = ExternalId.From(_world.Linear.ProjectMilestoneId("Rotate keys"));

        var read = await _reads.Milestone(_settings, id, Ct);

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : "");
        Assert.Null(read.Value);
    }

    [Fact]
    public async Task An_issue_of_an_unlisted_team_is_dropped_from_a_two_team_project()
    {
        var read = await _reads.Milestone(_settings, ExternalId.From(_world.Linear.ProjectMilestoneId("Both teams")), Ct);

        var view = Assert.IsType<LinearMilestoneView>(read.Value);
        Assert.Equal(["ENG-3"], view.Issues.Select(static i => i.Key.ToString()), StringComparer.Ordinal);
        Assert.False(view.HasMoreIssues);
    }

    [Fact]
    public async Task An_empty_team_list_keeps_every_issue()
    {
        var every = LinearSettings.Create(_world.Linear.Url.ToString(), "env:" + LinearHubWorld.KeyName, []).Value;

        var read = await _reads.Milestone(every, ExternalId.From(_world.Linear.ProjectMilestoneId("Both teams")), Ct);

        var view = Assert.IsType<LinearMilestoneView>(read.Value);
        Assert.Equal(["ENG-3", "WEB-2"], view.Issues.Select(static i => i.Key.ToString()), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_milestone_with_more_than_50_issues_says_there_are_more()
    {
        var read = await _reads.Milestone(_settings, ExternalId.From(_world.Linear.ProjectMilestoneId("Very long")), Ct);

        var view = Assert.IsType<LinearMilestoneView>(read.Value);
        Assert.Equal((50, true), (view.Issues.Count, view.HasMoreIssues));
    }

    [Fact]
    public async Task A_refused_key_passes_through_as_SND_CONTEXT_071()
    {
        _world.Linear.Switches.RevokeKey = true;
        var id = ExternalId.From(_world.Linear.ProjectMilestoneId("Ship checkout"));

        var read = await _reads.Milestone(_settings, id, Ct);

        Assert.True(read.IsError);
        Assert.Equal("SND-CONTEXT-071", read.Error.Code);
    }
}
