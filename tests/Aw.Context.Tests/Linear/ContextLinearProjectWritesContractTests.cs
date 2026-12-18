using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Context.Tests.Linear;

/// <summary>
/// The Linear project writes (issue 4980) over the real facade, built through the container on the stateful fake Linear and a real SQLite store: the contract, and what only the whole path shows. A retry with the same client id never makes a second project or update, and a posted update is
/// in the store Linear's feed fills, so a read shows it without a tick.
/// </summary>
[Trait("Lane", "integration")]
public sealed class ContextLinearProjectWritesContractTests : ContextLinearProjectWritesContract<IContextLinearProjectWrites>, IAsyncLifetime
{
    private static readonly LinearClientId _clientId = LinearClientId.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7").Value;
    private LinearHubWorld _world = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ExternalId Project => ExternalId.From(_world.Linear.ProjectId("Retry budget"));

    private ILinearProjectUpdateStore Store => _world.Provider.GetRequiredService<ILinearProjectUpdateStore>();

    protected override JsonElement? HumanSettings => _world.Scope.Settings;

    protected override ExternalId TeamId => ExternalId.From(_world.Linear.TeamId("ENG"));

    public async ValueTask InitializeAsync() => _world = await LinearHubWorld.Start(static seed => seed.Team("ENG").Team("OPS").Member("Ada Fixture").Project("Retry budget"));

    public ValueTask DisposeAsync() => _world.DisposeAsync();

    protected override IContextLinearProjectWrites Create() => _world.Provider.GetRequiredService<IContextLinearProjectWrites>();

    protected override ExternalId ExistingProject(IContextLinearProjectWrites writes) => Project;

    protected override int Sent(IContextLinearProjectWrites writes) => _world.Linear.RequestBodies.Count;

    protected override int WritesSent(IContextLinearProjectWrites writes) => _world.Linear.RequestBodies.Count(static b => Query(b).StartsWith("mutation", StringComparison.Ordinal));

    protected override IReadOnlyList<LinearClientId> ClientIdsSent(IContextLinearProjectWrites writes) =>
        [.. _world.Linear.RequestBodies.Where(static b => Query(b).StartsWith("mutation", StringComparison.Ordinal)).Select(static b => (string?)JsonNode.Parse(b)?["variables"]?["input"]?["id"]).OfType<string>().Select(static id => LinearClientId.Parse(id).Value)];

    protected override void MakeNextWriteUnknown(IContextLinearProjectWrites writes) => _world.Linear.Switches.DropBeforeApplying = true;

    private static string Query(string body) => ((string?)JsonNode.Parse(body)?["query"])?.TrimStart() ?? "";

    [Fact]
    public async Task A_posted_update_is_in_the_store_as_linear_answered_it_without_a_tick()
    {
        var posted = (await Create().PostProjectUpdate(Project, new LinearProjectUpdateDraft("offTrack", "Blocked on the migration.", _clientId), _world.Scope, Ct)).Value;

        var row = Assert.Single((await Store.ForProject(Project, 10, Ct)).Value);
        Assert.Equal(Assert.IsType<LinearProjectUpdatePosted>(posted).Update, row);
        Assert.Equal((_clientId.Value, "offTrack", "Blocked on the migration."), (row.Id.Value, row.Health, row.Body));
        Assert.Equal(_world.Linear.MemberId("Fixture Viewer"), row.AuthorId.Value);
    }

    [Fact]
    public async Task An_update_that_landed_with_no_answer_is_found_by_its_client_id_and_stored()
    {
        _world.Linear.Switches.NoAnswer = true;

        var posted = Assert.IsType<LinearProjectUpdatePosted>((await Create().PostProjectUpdate(Project, new LinearProjectUpdateDraft("onTrack", "Fine.", _clientId), _world.Scope, Ct)).Value);

        Assert.True(posted is { FoundOnReread: true, Stored: true });
        _ = Assert.Single((await Store.ForProject(Project, 10, Ct)).Value);
    }

    [Fact]
    public async Task Sending_the_same_client_id_again_answers_the_first_write_and_makes_no_second_one()
    {
        var writes = Create();
        var draft = new LinearProjectDraft("Q3 billing", [TeamId]);
        var update = new LinearProjectUpdateDraft("onTrack", "Fine.", _clientId);

        _ = (await writes.CreateProject(draft, _clientId, _world.Scope, Ct)).Value;
        var project = Assert.IsType<LinearProjectWriteApplied>((await writes.CreateProject(draft, _clientId, _world.Scope, Ct)).Value);
        _ = (await writes.PostProjectUpdate(Project, update, _world.Scope, Ct)).Value;
        var posted = Assert.IsType<LinearProjectUpdatePosted>((await writes.PostProjectUpdate(Project, update, _world.Scope, Ct)).Value);

        Assert.True(project.FoundOnReread && posted.FoundOnReread);
        _ = Assert.Single(_world.Linear.WrittenProjects);
        _ = Assert.Single(_world.Linear.ProjectUpdates);
    }

    [Fact]
    public async Task An_edit_clears_the_description_the_lead_and_a_date_in_linear()
    {
        var writes = Create();
        var ada = ExternalId.From(_world.Linear.MemberId("Ada Fixture"));
        _ = (await writes.CreateProject(new LinearProjectDraft("Q3 billing", [TeamId], "Usage based", ada, new DateOnly(2026, 7, 1), new DateOnly(2026, 9, 30)), _clientId, _world.Scope, Ct)).Value;
        var before = Assert.Single(_world.Linear.WrittenProjects);

        var change = new LinearProjectChange(Description: LinearFieldChange.Set<string?>(value: null), LeadId: LinearFieldChange.Set<ExternalId?>(value: null), StartDate: LinearFieldChange.Set<DateOnly?>(value: null));
        var after = Assert.IsType<LinearProjectWriteApplied>((await writes.ChangeProject(ExternalId.From(_clientId.Value), change, _world.Scope, Ct)).Value).Project;

        Assert.Equal(("Usage based", "Ada Fixture", "2026-07-01", "2026-09-30"), (before.Description, before.Lead, before.StartDate, before.TargetDate));
        Assert.Equal((null, null, null, new DateOnly(2026, 9, 30)), (after.Description, after.LeadId, after.StartDate, after.TargetDate));
    }

    [Fact]
    public async Task A_project_outside_the_profiles_teams_is_005_and_no_write_goes_out()
    {
        var writes = Create();
        var opsId = LinearClientId.Parse("2a9d3f41-6b12-4e78-9c31-7a55e12b8890").Value;
        var opsSettings = JsonDocument.Parse(new JsonObject
        {
            ["sources"] = new JsonObject { ["linear"] = new JsonObject { ["url"] = _world.Linear.Url.ToString(), ["teams"] = new JsonArray("OPS"), ["token"] = "env:" + LinearHubWorld.KeyName, ["writeToken"] = "env:" + LinearHubWorld.KeyName } },
        }.ToJsonString()).RootElement.Clone();
        var opsScope = _world.Scope with { Settings = opsSettings };
        var opsTeam = ExternalId.From(_world.Linear.TeamId("OPS"));
        _ = (await writes.CreateProject(new LinearProjectDraft("Ops only", [opsTeam]), opsId, opsScope, Ct)).Value;

        var project = ExternalId.From(opsId.Value);
        var writesBefore = WritesSent(writes);

        Assert.Equal("SND-LINEAR-005", (await writes.LiveProject(project, _world.Scope, Ct)).Error.Code);
        Assert.Equal("SND-LINEAR-005", (await writes.ChangeProject(project, new LinearProjectChange(Name: LinearFieldChange.Set("Renamed")), _world.Scope, Ct)).Error.Code);
        Assert.Equal("SND-LINEAR-005", (await writes.PostProjectUpdate(project, new LinearProjectUpdateDraft("onTrack", "Update", _clientId), _world.Scope, Ct)).Error.Code);
        Assert.Equal(writesBefore, WritesSent(writes));
    }
}
