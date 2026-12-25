using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;
using Aw.Context.Testing.Records;
using Aw.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Context.Tests.Linear;

/// <summary>My work SQL filtering on <see cref="IContextIssues"/> (#5258): issues assigned to the viewer or in visible projects they lead, deduplicated before paging and counts.</summary>
[Trait("Lane", "integration")]
public sealed class LinearIssueMyWorkReadsTests : IAsyncLifetime
{
    private LinearHubWorld _world = null!;
    private string _ada = "";
    private string _bo = "";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _world = await LinearHubWorld.Start(static seed => seed
            .Team("ENG")
            .Member("Ada Fixture").Member("Bo Fixture")
            .Project("Led").Project("Other").Project("Hidden")
            .Issue("ENG", "Assigned outside projects", new FakeLinearIssueSeed { State = "Todo", Assignee = "Ada Fixture" })
            .Issue("ENG", "Teammate on led project", new FakeLinearIssueSeed { State = "In Progress", Assignee = "Bo Fixture", Project = "Led" })
            .Issue("ENG", "Unassigned on led project", new FakeLinearIssueSeed { State = "Todo", Project = "Led" })
            .Issue("ENG", "Matches both", new FakeLinearIssueSeed { State = "In Progress", Assignee = "Ada Fixture", Project = "Led" })
            .Issue("ENG", "Unrelated issue", new FakeLinearIssueSeed { State = "Todo", Assignee = "Bo Fixture", Project = "Other" })
            .Issue("ENG", "Completed on led project", new FakeLinearIssueSeed { State = "Done", Assignee = "Bo Fixture", Project = "Led" })
            .Issue("ENG", "On hidden project", new FakeLinearIssueSeed { State = "Todo", Assignee = "Bo Fixture", Project = "Hidden" }));
        _ada = _world.Linear.MemberId("Ada Fixture");
        _bo = _world.Linear.MemberId("Bo Fixture");
        _ = await _world.Tick();
        await SeedProjects();
    }

    public ValueTask DisposeAsync() => _world.DisposeAsync();

    private async Task SeedProjects()
    {
        var store = _world.Provider.GetRequiredService<IRecordStore>();
        var writes = new[]
        {
            Project(_world.Linear.ProjectId("Led"), "Led", "linear:ENG", _ada, "Ada Fixture"),
            Project(_world.Linear.ProjectId("Other"), "Other", "linear:ENG", _bo, "Bo Fixture"),
            Project(_world.Linear.ProjectId("Hidden"), "Hidden", "linear:OPS", _ada, "Ada Fixture"),
        };
        _ = await store.Commit(RecordSamples.Batch(LinearSourceIds.Projects, 1, [.. writes.Select(static r => RecordSamples.Write(r, r.Title))]) with { Position = null }, Ct);
    }

    private static StoredRecord Project(string id, string title, string audience, string leadId, string leadName) =>
        RecordSamples.Record("linear:project/" + id, source: LinearSourceIds.Projects) with
        {
            Kind = RecordKind.Project,
            Title = title,
            Audience = AudienceKey.From(audience),
            State = RecordState.Open,
            StateRaw = "started",
            Links = [new RecordLink("linear:user/" + leadId, RecordLinkKind.LedBy, leadName)],
        };

    private async Task<T> Facade<T>(Func<IContextIssues, ValueTask<Result<T>>> call)
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var result = await call(scope.ServiceProvider.GetRequiredService<IContextEngine>());
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : "");
        return result.Value;
    }

    private Task<LinearIssuePage> List(LinearIssueFilter filter, LinearIssueCursor? after = null) =>
        Facade(i => i.IssueList(filter, after, _world.Scope, Ct));

    private static string[] Identifiers(LinearIssuePage page) => [.. page.Issues.Select(static i => i.Fields.Identifier)];

    [Fact]
    public async Task My_work_matches_assigned_or_led_projects_and_deduplicates_before_paging_and_counts()
    {
        var filter = new LinearIssueFilter(StateTypes: ["triage", "backlog", "unstarted", "started"], Limit: 2)
        {
            ProjectLead = ExternalId.From(_ada),
            IncludeAssignedToLead = true,
        };

        var first = await List(filter);
        var second = await List(filter, first.Next);
        var counts = await Facade(i => i.IssueCounts(filter, _world.Scope, Ct));

        Assert.Equal(["ENG-4", "ENG-3"], Identifiers(first), StringComparer.Ordinal);
        Assert.NotNull(first.Next);
        Assert.Equal(["ENG-2", "ENG-1"], Identifiers(second), StringComparer.Ordinal);
        Assert.Null(second.Next);
        Assert.Equal(4, counts.Total);
    }

    [Fact]
    public async Task Projects_I_lead_includes_teammate_and_unassigned_issues_and_excludes_assigned_outside_projects()
    {
        var filter = new LinearIssueFilter(StateTypes: ["triage", "backlog", "unstarted", "started"])
        {
            ProjectLead = ExternalId.From(_ada),
        };

        var page = await List(filter);

        Assert.Equal(["ENG-4", "ENG-3", "ENG-2"], Identifiers(page), StringComparer.Ordinal);
    }

    [Fact]
    public async Task My_work_combines_assignee_with_and_and_allows_completed_states()
    {
        var byAssignee = await List(new LinearIssueFilter(Assignee: ExternalId.From(_bo), StateTypes: ["triage", "backlog", "unstarted", "started"])
        {
            ProjectLead = ExternalId.From(_ada),
            IncludeAssignedToLead = true,
        });
        var allStates = await List(new LinearIssueFilter
        {
            ProjectLead = ExternalId.From(_ada),
            IncludeAssignedToLead = true,
        });

        Assert.Equal(["ENG-2"], Identifiers(byAssignee), StringComparer.Ordinal);
        Assert.Contains("ENG-6", Identifiers(allStates), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Led_project_matching_respects_audience_and_ignores_removed_projects()
    {
        var filter = new LinearIssueFilter(StateTypes: ["triage", "backlog", "unstarted", "started"])
        {
            ProjectLead = ExternalId.From(_ada),
        };

        // ENG-7 belongs to Hidden whose audience is linear:OPS (outside the profile's ENG audience).
        Assert.DoesNotContain("ENG-7", Identifiers(await List(filter)), StringComparer.Ordinal);

        var ledKey = "linear:project/" + _world.Linear.ProjectId("Led");
        _world.Sql($"UPDATE source_record SET removed_at = '2026-01-02T08:00:00.0000000Z' WHERE key = '{ledKey}'");

        Assert.Empty((await List(filter)).Issues);
    }
}
