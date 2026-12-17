using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Infrastructure.Linear;
using Aw.Context.Testing.Linear;
using Aw.Kernel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Linear;

/// <summary>The filter choices read whole from the stateful fake Linear (issue 5257): every page of every list, the nested ones too.</summary>
[Trait("Lane", "integration")]
public sealed class LinearChoicesReaderTests
{
    // why: one more than Linear serves on any page (250), so a list of this size always has a second page
    private const int Many = 251;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Numbered(string word, int n) => string.Create(CultureInfo.InvariantCulture, $"{word} {n:D3}");

    private static FakeLinearSeed Times(FakeLinearSeed seed, int count, Action<FakeLinearSeed, int> add)
    {
        for (var n = 1; n <= count; n++)
        {
            add(seed, n);
        }

        return seed;
    }

    private static async Task<T> Read<T>(FakeLinear linear, Func<ILinearLookups, LinearSettings, ValueTask<Result<T>>> read, params string[] teams)
    {
        using var harness = new LinearSourceHarness(linear.Url, linear.Token, "ENG");
        var settings = LinearSettings.Create(linear.Url.ToString(), LinearSourceHarness.Pointer, teams).Value;
        var answer = await read(new LinearLookups(harness.Sources), settings);
        Assert.True(answer.IsSuccess, answer.IsError ? answer.Error.Message : null);
        return answer.Value;
    }

    [Fact]
    public async Task Every_member_label_and_cycle_of_a_team_is_read_past_the_first_page()
    {
        await using var linear = await FakeLinear.Start(seed => Times(seed.Team("ENG"), Many, static (s, n) => s
            .Member(Numbered("Member", n)).Label(Numbered("Label", n), "ENG")
            .Cycle(Numbered("Cycle", n), "ENG", LinearSourceHarness.Now.AddDays(14 * (n - Many)), LinearSourceHarness.Now.AddDays(14 * (n - Many + 1)))));

        var team = Assert.Single(await Read(linear, static (l, s) => l.Fetch(s, Ct), "ENG"));

        Assert.Equal(Many + 1, team.Members.Count);   // the fake's own viewer is a member too
        Assert.Equal(Numbered("Member", Many), team.Members[^1].Name);
        Assert.Equal(Many, team.Labels.Count);
        Assert.Contains(team.Cycles, static c => string.Equals(c.Name, Numbered("Cycle", Many), StringComparison.Ordinal));   // the current one, the last Linear lists
    }

    [Fact]
    public async Task Every_team_is_read_past_the_first_page()
    {
        await using var linear = await FakeLinear.Start(static seed => Times(seed, 60, static (s, n) => s.Team(string.Create(CultureInfo.InvariantCulture, $"T{n}"))));

        var teams = await Read(linear, static (l, s) => l.Fetch(s, Ct));

        Assert.Equal(60, teams.Count);
        Assert.All(teams, static t => Assert.Equal(5, t.States.Count));
    }

    [Fact]
    public async Task A_project_found_only_on_the_second_page_is_read_with_its_lead_and_teams()
    {
        await using var linear = await FakeLinear.Start(static seed => Times(seed.Team("ENG").Team("OPS").Member("Ada Fixture"), Many, static (s, n) => s.Project(Numbered("Project", n)))
            .Project("Last", ["ENG", "OPS"], "Ada Fixture"));

        var projects = await Read(linear, static (l, s) => l.FetchProjects(s, Ct), "ENG");

        Assert.Equal(Many + 1, projects.Count);
        var last = projects.Single(static p => string.Equals(p.Name, "Last", StringComparison.Ordinal));
        Assert.Equal("started", last.State);
        Assert.Equal(linear.MemberId("Ada Fixture"), last.LeadId?.Value);
        Assert.Equal([linear.TeamId("ENG"), linear.TeamId("OPS")], last.TeamIds.Select(static t => t.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Only_the_projects_the_named_teams_see_are_read()
    {
        await using var linear = await FakeLinear.Start(static seed => seed.Team("ENG").Team("OPS").Project("Ours", ["ENG"]).Project("Theirs", ["OPS"]));

        Assert.Equal("Ours", Assert.Single(await Read(linear, static (l, s) => l.FetchProjects(s, Ct), "ENG")).Name);
        Assert.Equal(2, (await Read(linear, static (l, s) => l.FetchProjects(s, Ct))).Count);
    }

    [Fact]
    public async Task Every_team_of_a_project_is_read_past_the_nested_lists_first_page()
    {
        await using var linear = await FakeLinear.Start(static seed => Times(seed, 60, static (s, n) => s.Team(string.Create(CultureInfo.InvariantCulture, $"T{n}"))).Project("Wide"));

        Assert.Equal(60, Assert.Single(await Read(linear, static (l, s) => l.FetchProjects(s, Ct))).TeamIds.Count);
    }

    [Fact]
    public async Task Every_initiative_is_read_past_the_first_page_with_its_owner_and_parent()
    {
        await using var linear = await FakeLinear.Start(static seed => Times(seed.Team("ENG").Member("Ada Fixture"), Many, static (s, n) => s.Initiative(Numbered("Initiative", n)))
            .Project("Launch").Initiative("Last", ["Launch"], Numbered("Initiative", 1), "Ada Fixture"));

        var initiatives = await Read(linear, static (l, s) => l.FetchInitiatives(s, Ct), "ENG");

        Assert.Equal(Many + 1, initiatives.Count);
        var last = initiatives.Single(static i => string.Equals(i.Name, "Last", StringComparison.Ordinal));
        Assert.Equal("Active", last.Status);
        Assert.Equal(linear.MemberId("Ada Fixture"), last.OwnerId?.Value);
        Assert.Equal(linear.InitiativeId(Numbered("Initiative", 1)), last.ParentId?.Value);
        Assert.Equal(linear.ProjectId("Launch"), Assert.Single(last.ProjectIds).Value);
    }

    [Fact]
    public async Task Every_project_of_an_initiative_is_read_past_the_nested_lists_first_page_without_the_childrens()
    {
        await using var linear = await FakeLinear.Start(static seed => Times(seed.Team("ENG"), Many, static (s, n) => s.Project(Numbered("Project", n)))
            .Initiative("Wide", [.. Enumerable.Range(1, Many).Select(static n => Numbered("Project", n))]));

        var initiative = Assert.Single(await Read(linear, static (l, s) => l.FetchInitiatives(s, Ct)));

        Assert.Equal(Many, initiative.ProjectIds.Distinct().Count());
        Assert.All(linear.RequestBodies, static b => Assert.Contains("includeSubInitiatives: false", (string?)JsonNode.Parse(b)!["query"], StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{"data":{"projects":{"nodes":[{"id":"p1","name":"Launch"}],"pageInfo":{"hasNextPage":true,"endCursor":null}}}}""")]
    [InlineData("""{"data":{"projects":{"nodes":[{"id":"p1","name":"Launch","teams":{"nodes":[],"pageInfo":{"hasNextPage":true,"endCursor":null}}}],"pageInfo":{"hasNextPage":false,"endCursor":null}}}}""")]
    public async Task A_list_that_says_there_is_more_but_not_where_is_an_error_never_a_shorter_list(string reply)
    {
        using var http = new HttpClient(new CannedHandler(reply));
        var sources = new LinearSources(new LinearSourceParts(http, static _ => "a-key", new FakeTimeProvider(LinearSourceHarness.Now), NullLogger<LinearClient>.Instance));
        var settings = LinearSettings.Create("http://127.0.0.1:1/graphql", LinearSourceHarness.Pointer, ["ENG"]).Value;

        var read = await new LinearLookups(sources).FetchProjects(settings, Ct);

        Assert.True(read.IsError);
        Assert.Equal(ContextErrors.LinearUnexpectedReply.Code, read.Error.Code);
    }

    /// <summary>Answers every request with one reply.</summary>
    private sealed class CannedHandler(string reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(reply) });
    }
}
