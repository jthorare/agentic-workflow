using System.Text.Json;
using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Projects;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Features.LinearSideFacts;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.LinearReads;

/// <summary>The workspace's lookups read from Context (issue 5257): every value is a Linear id, a failed part keeps its last stored rows beside its code, and "not set up", "not read yet" and "failed" never look like an empty workspace.</summary>
[Lane(TestLane.Unit)]
public sealed class ContextLinearWorkspaceLookupsTests
{
    private readonly SliceHarness _slice = new();
    private readonly LinearEngineProxy _engine = LinearEngineProxy.Create();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ContextLinearSideFacts Facts()
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Context: JsonDocument.Parse("{}").RootElement.Clone());
        _slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        return new ContextLinearSideFacts(_slice.Profiles, _slice.Callers, _engine.Proxy, _slice.Clock, new LinearScopes(_slice.Profiles, _slice.Callers).Write);
    }

    private async Task<LinearWorkspaceLookupsResponse> Read(LinearFilterChoices choices)
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        _engine.Choices = LinearChoiceData.OwnerOnly(choices);
        var result = await Facts().WorkspaceLookups(Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        return result.Value;
    }

    [Fact]
    public async Task Every_team_is_offered_with_its_own_choices_a_never_synced_one_included()
    {
        var read = await Read(LinearChoiceData.Full());

        Assert.True(read.Connected);
        Expect.Equal(new LinearWorkspaceRef("acme"), read.Workspace);
        Expect.Sequence(["ENG", "OPS"], read.Teams.Select(static t => t.Key));
        var eng = read.Teams[0];
        Assert.Equal(LinearChoiceData.EngTeam, eng.Uuid);
        Assert.Equal("Engineering", eng.Name);
        Expect.Sequence(["Todo", "In Progress"], eng.States.Select(static s => s.Name));
        Expect.Sequence(["Joi Example", "Former Member"], eng.Members.Select(static m => m.Name));
        Expect.Equal("bug", Expect.Only(eng.Labels).Name);
        var cycle = Expect.Only(eng.Cycles);
        Expect.Equal(("Cycle 14", true), (cycle.Name, cycle.Current));
        var ops = read.Teams[1];
        Assert.Null(ops.Uuid);
        Assert.Null(ops.SyncedAt);
        Assert.Empty(ops.States);
    }

    [Fact]
    public async Task Two_projects_of_one_name_stay_apart_by_id_and_team()
    {
        var read = await Read(LinearChoiceData.Full());

        Expect.Sequence(["Roadmap", "Roadmap"], read.Projects.Select(static p => p.Name));
        Expect.Sequence([LinearChoiceData.EngRoadmap, LinearChoiceData.OpsRoadmap], read.Projects.Select(static p => p.Uuid));
        Expect.Sequence([LinearChoiceData.EngTeam, LinearChoiceData.OpsTeam], read.Projects.SelectMany(static p => p.TeamUuids));
        Assert.Equal(LinearChoiceData.Viewer, read.Projects[0].LeadUuid);
        Assert.Equal("started", read.Projects[0].State);
        Assert.Null(read.Projects[1].LeadUuid);
    }

    [Fact]
    public async Task An_initiative_names_its_owner_and_its_projects_in_every_team()
    {
        var read = await Read(LinearChoiceData.Full());

        var initiative = Expect.Only(read.Initiatives);
        Expect.Equal((LinearChoiceData.Initiative, "Reliability"), (initiative.Uuid, initiative.Name));
        Assert.Equal(LinearChoiceData.Viewer, initiative.OwnerUuid);
        Expect.Sequence([LinearChoiceData.EngRoadmap, LinearChoiceData.OpsRoadmap], initiative.ProjectUuids);
    }

    [Fact]
    public async Task With_every_part_read_the_sync_time_is_the_oldest_parts_and_nothing_failed()
    {
        var read = await Read(LinearChoiceData.Full());

        Expect.Equal(LinearChoiceData.ProjectsAt, read.SyncedAt);
        Assert.Empty(read.Failed);
    }

    [Fact]
    public async Task A_failed_part_is_named_with_its_code_and_its_last_stored_rows_are_still_served()
    {
        var read = await Read(LinearChoiceData.ProjectsFailed());

        Expect.Equal(new LinearPartFailure("projects", LinearChoiceData.Down), Expect.Only(read.Failed));
        Expect.Equal(2, read.Projects.Count);
        Expect.Equal(LinearChoiceData.ProjectsAt, read.SyncedAt);
    }

    [Fact]
    public async Task A_first_read_that_failed_for_every_part_is_three_failures_not_an_empty_workspace()
    {
        var read = await Read(LinearFilterChoices.Empty with { Parts = [.. LinearFilterChoices.Empty.Parts.Select(static p => p with { Code = LinearChoiceData.Down })] });

        Assert.True(read.Connected);
        Assert.Null(read.SyncedAt);
        Expect.Sequence(["teams", "projects", "initiatives"], read.Failed.Select(static f => f.Part));
    }

    [Fact]
    public async Task A_part_no_sync_has_read_yet_leaves_the_sync_time_null()
    {
        var full = LinearChoiceData.Full();

        var read = await Read(full with { Initiatives = [], Parts = [full.Parts[0], full.Parts[1], full.Parts[2] with { SyncedAt = null }] });

        Assert.Null(read.SyncedAt);
        Assert.Empty(read.Failed);
    }

    [Fact]
    public async Task A_part_that_never_read_and_failed_does_not_hide_when_the_others_were_read()
    {
        var full = LinearChoiceData.Full();

        var read = await Read(full with { Initiatives = [], Parts = [full.Parts[0], full.Parts[1], new LinearLookupPartState(LinearLookupPart.Initiatives, SyncedAt: null, LinearChoiceData.Down)] });

        Expect.Equal(LinearChoiceData.ProjectsAt, read.SyncedAt);
        Expect.Equal("initiatives", Expect.Only(read.Failed).Part);
    }

    [Fact]
    public async Task Without_a_linear_source_the_answer_is_not_connected_and_empty()
    {
        _engine.Feeds = Results.Success<IReadOnlyList<SourceProgress>>([]);

        var read = await Read(LinearFilterChoices.Empty);

        Assert.False(read.Connected);
        Assert.Null(read.Viewer);
        Assert.Null(read.Workspace);
        Assert.Empty(read.Teams);
        Assert.Empty(read.Failed);
    }

    [Fact]
    public async Task The_viewer_is_the_owner_of_the_key_and_unknown_when_context_cannot_say()
    {
        _engine.Facts = new ProjectFactsAnswer(new UserRef(ExternalId.From(LinearChoiceData.Viewer), "Joi Example"), [], [], ["ENG"], FirstReadDone: true);
        Expect.Equal(new LinearPerson(LinearChoiceData.Viewer, "Joi Example"), (await Read(LinearChoiceData.Full())).Viewer);

        _engine.Facts = ContextErrors.AllSourcesUnavailable.With("the store is busy");
        Assert.Null((await Read(LinearChoiceData.Full())).Viewer);
    }

    [Fact]
    public async Task A_session_is_refused_SND_CONTEXT_020()
    {
        using var entered = _slice.Callers.Enter(A.Caller().InRepo("web").Build());
        _engine.Choices = LinearChoiceData.OwnerOnly(LinearChoiceData.Full());

        var result = await Facts().WorkspaceLookups(Token);

        Expect.Equal(ContextErrors.SessionsDisabled.Code, result.Error.Code);
    }

    [Fact]
    public async Task A_store_that_cannot_be_read_is_the_answers_error()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        _engine.Choices = static _ => ContextErrors.AllSourcesUnavailable.With("the store is busy");

        var result = await Facts().WorkspaceLookups(Token);

        Expect.Equal(ContextErrors.AllSourcesUnavailable.Code, result.Error.Code);
    }
}
