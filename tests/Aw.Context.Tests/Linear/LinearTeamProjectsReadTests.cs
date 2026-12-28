using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Context.Core.Linear;
using Aw.Context.Infrastructure.Linear;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Linear;

/// <summary>The live list of one team's projects (issue 6102): the team filter Linear gets, the pages read and where it stops.</summary>
[Trait("Lane", "unit")]
public sealed class LinearTeamProjectsReadTests
{
    private static readonly DateTimeOffset _at = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly LinearSettings _settings = LinearSettings.Create("http://127.0.0.1:1/graphql", "env:LINEAR_FIXTURE_KEY", ["SPL"]).Value;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (LinearProjectLiveReads Reads, FakeLinearProjects Fake) ReadsOf(int projects) =>
        ReadsOf([.. Enumerable.Range(0, projects).Select(static i => FakeLinearProjects.Node("p" + i.ToString("D3", CultureInfo.InvariantCulture), _at.AddMinutes(-i)))]);

    private static (LinearProjectLiveReads Reads, FakeLinearProjects Fake) ReadsOf(IReadOnlyList<JsonObject> nodes)
    {
        var fake = new FakeLinearProjects(nodes);
        var parts = new LinearSourceParts(new HttpClient(fake), static _ => "fixture-key", new FakeTimeProvider(_at), new CapturingLogger<LinearClient>());
        return (new LinearProjectLiveReads(new LinearSources(parts)), fake);
    }

    [Fact]
    public async Task Linear_is_asked_for_that_teams_projects_and_each_comes_with_its_name_state_and_link()
    {
        var (reads, fake) = ReadsOf(1);

        var listed = (await reads.TeamProjects(_settings, "SPL", Ct)).Value!;

        var project = Assert.Single(listed.Projects);
        Assert.Equal(("p000", "Project p000", "started", "https://linear.app/x/project/p000", false), (project.Id.Value, project.Name, project.State, project.Url, listed.More));
        Assert.Equal("SPL", (string?)Assert.Single(fake.Variables)["filter"]?["accessibleTeams"]?["some"]?["key"]?["in"]?[0]);
    }

    [Fact]
    public async Task The_lead_comes_by_name_and_a_repeated_project_is_listed_once()
    {
        var node = FakeLinearProjects.Node("p1", _at);
        node["lead"] = new JsonObject { ["id"] = "u1", ["name"] = "Ada Fixture" };
        var (reads, _) = ReadsOf([node, (JsonObject)node.DeepClone()]);

        var listed = (await reads.TeamProjects(_settings, "SPL", Ct)).Value!;

        Assert.Equal("Ada Fixture", Assert.Single(listed.Projects).LeadName);
    }

    [Theory]
    [InlineData(120, 3, 120, false)]
    [InlineData(200, 4, 200, false)]
    [InlineData(201, 4, 200, true)]
    public async Task Pages_are_read_up_to_200_projects_and_the_rest_is_said(int stored, int requests, int listed, bool more)
    {
        var (reads, fake) = ReadsOf(stored);

        var answer = (await reads.TeamProjects(_settings, "SPL", Ct)).Value!;

        Assert.Equal((requests, listed, more), (fake.Variables.Count, answer.Projects.Count, answer.More));
    }

    [Fact]
    public async Task A_team_the_settings_do_not_name_is_not_asked_about()
    {
        var (reads, fake) = ReadsOf(1);

        var answer = await reads.TeamProjects(_settings, "OPS", Ct);

        Assert.Null(answer.Value);
        Assert.Empty(fake.Variables);
    }
}
