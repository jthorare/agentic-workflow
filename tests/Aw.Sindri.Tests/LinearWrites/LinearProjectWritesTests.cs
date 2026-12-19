using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.LinearReads;

namespace Aw.Sindri.Tests.LinearWrites;

/// <summary>The owner's Linear project writes (boards spec D5, #4980): who may make one, what is checked before anything is sent, what Context is sent, and what is recorded.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearProjectWritesTests
{
    private const string ClientId = LinearProjectWriteScenarios.ClientId;
    private const string ProjectId = LinearProjectWriteScenarios.ProjectId;
    private const string Joi = LinearProjectWriteScenarios.Joi;
    private const string Sam = LinearProjectWriteScenarios.Sam;
    private const string OtherSam = "00000000-0000-4000-8000-0000000000a3";

    private readonly SliceHarness _slice = new();
    private readonly InMemoryProfiles _profiles = new();
    private readonly FakeContextLinearProjectWrites _writes = new();
    private readonly FakeLinearWriteRecorder _recorder = new();
    private readonly FakeLinearSideFacts _side = new FakeLinearSideFacts()
        .WithTeam(Team("ENG", "t-eng", new(Joi, "Joi Example", Active: true), new(Sam, "Sam Lee", Active: true), new("u-gone", "Ana Gone", Active: false)))
        .WithTeam(Team("OPS", "t-ops", new(Sam, "Sam Lee", Active: true), new("u-joi-2", "joi example", Active: true)))
        .WithTeam(Team("DUP", "t-dup", new(Sam, "Sam Lee", Active: true), new(OtherSam, "Sam Lee", Active: true), new(Joi, "Joi Example", Active: true)))
        .WithTeam(Team("NEW", id: null));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static LinearLookupsResponse Team(string key, string? id, params LinearMemberOption[] members) => new(new LinearTeamRef(id, key, key), SyncedAt: null, [], members, [], []);

    private LinearScopes Scopes()
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Context: JsonDocument.Parse("{}").RootElement.Clone());
        _profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        _ = _profiles.Save(_profiles.Live.Value, Token).AsTask().GetAwaiter().GetResult();
        return new LinearScopes(_profiles, _slice.Callers);
    }

    private ValueTask<Result<CreateLinearProjectResponse>> Create(CreateLinearProjectRequest request) =>
        new CreateLinearProjectService(_slice.Callers, Scopes(), new LinearTeamGate(_side), _writes, _recorder).Handle(request, Token);

    private ValueTask<Result<LinearProjectChangeResult>> Change(string set, string opened = "{}") =>
        new ChangeLinearProjectService(_slice.Callers, Scopes(), new LinearTeamGate(_side), _writes, _recorder).Handle(new ChangeLinearProjectRequest(ProjectId, Fields(opened), Fields(set)), Token);

    private ValueTask<Result<PostLinearProjectUpdateResponse>> Update(string project = ProjectId, string health = "onTrack") =>
        new PostLinearProjectUpdateService(_slice.Callers, Scopes(), _writes, _recorder).Handle(new PostLinearProjectUpdateRequest(project, ClientId, health, "On track for March."), Token);

    private static Dictionary<string, JsonElement> Fields(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateObject().ToDictionary(static p => p.Name, static p => p.Value.Clone(), StringComparer.Ordinal);
    }

    private IDisposable Owner() => _slice.Callers.Enter(A.Caller().Human().Build());

    [Fact]
    public async Task A_session_is_refused_every_project_write_and_nothing_is_sent_or_recorded()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        using var entered = _slice.Callers.Enter(A.Caller().Launched().InRepo("web").Build());

        var created = await Create(new CreateLinearProjectRequest(ClientId, "Billing", ["ENG"]));
        var changed = await Change("""{"name":"x"}""");
        var posted = await Update();

        Expect.Sequence(["SND-AUTH-002", "SND-AUTH-002", "SND-AUTH-002"], [created.Error.Code, changed.Error.Code, posted.Error.Code]);
        Assert.Empty(_writes.Calls);
        Assert.Empty(_recorder.Projects);
    }

    [Fact]
    public async Task A_create_sends_the_teams_ids_and_the_lead_found_by_name_and_is_recorded_by_its_client_id()
    {
        using var entered = Owner();

        var result = await Create(new CreateLinearProjectRequest(ClientId, "Billing", ["eng", " OPS ", "ENG"], "One path", "sam lee", new DateOnly(2026, 1, 12)));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var call = Assert.Single(_writes.Calls);
        Assert.Equal(ClientId, call.ClientId?.Value);
        Expect.Sequence(["t-eng", "t-ops"], call.Draft!.TeamIds.Select(static t => t.Value));
        Assert.Equal(("Billing", "One path", Sam, new DateOnly(2026, 1, 12), null), (call.Draft.Name, call.Draft.Description, call.Draft.LeadId?.Value, call.Draft.StartDate, call.Draft.TargetDate));
        Assert.Equal(("applied", "linear:project/" + ClientId, false), (result.Value.Outcome, result.Value.Project.Project, result.Value.Slow));
        Assert.Equal(new LinearProjectWrite("linear.project.created", "linear:project/" + ClientId, ClientId, Fields: null), Assert.Single(_recorder.Projects));
    }

    [Theory]
    [InlineData("not-a-uuid", "ENG", null, "SND-CLI-003")]
    [InlineData(ClientId, " ", null, "SND-CLI-003")]
    [InlineData(ClientId, "WEB", null, "SND-LINEAR-003")]
    [InlineData(ClientId, "NEW", null, "SND-LINEAR-006")]         // picked, never synced: no id to send
    [InlineData(ClientId, "ENG", "nobody", "SND-LINEAR-006")]
    [InlineData(ClientId, "ENG", "Ana Gone", "SND-LINEAR-006")]   // left the team
    [InlineData(ClientId, "ENG,OPS", "Joi Example", "SND-LINEAR-006")]   // two members have that name
    public async Task A_create_that_names_nothing_Sindri_knows_is_refused_and_sends_nothing(string clientId, string teams, string? lead, string code)
    {
        using var entered = Owner();

        var result = await Create(new CreateLinearProjectRequest(clientId, "Billing", teams.Split(','), Lead: lead));

        Assert.Equal(code, result.Error.Code);
        Assert.Empty(_writes.Calls);
    }

    [Fact]
    public async Task A_lead_two_members_share_the_name_of_is_taken_by_id()
    {
        using var entered = Owner();

        var result = await Create(new CreateLinearProjectRequest(ClientId, "Billing", ["ENG", "OPS"], Lead: Joi));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(Joi, Assert.Single(_writes.Calls).Draft!.LeadId?.Value);
    }

    [Fact]
    public async Task A_create_nobody_confirmed_is_011_with_the_client_id_to_retry_with_and_records_nothing()
    {
        using var entered = Owner();
        _writes.Next(new LinearProjectWriteUnknown());

        var result = await Create(new CreateLinearProjectRequest(ClientId, "Billing", ["ENG"]));

        Assert.Equal("SND-LINEAR-011", result.Error.Code);
        Assert.Contains(ClientId, result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(ClientId, result.Error.Extensions!.Single(static m => m.Key == "clientId").Value.GetString());
        Assert.Empty(_recorder.Projects);
    }

    [Fact]
    public async Task An_edit_sends_only_the_fields_set_and_records_their_names()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        using var entered = Owner();

        var result = await Change("""{"targetDate":null,"lead":"Sam Lee","description":""}""");

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var change = Assert.Single(_writes.Calls, static c => c.Method == "ChangeProject").Change!;
        Assert.Equal((false, true, true, false, true), (change.Name.IsSet, change.Description.IsSet, change.LeadId.IsSet, change.StartDate.IsSet, change.TargetDate.IsSet));
        Assert.Equal((null, Sam, null), (change.Description.Value, change.LeadId.Value?.Value, change.TargetDate.Value));
        Assert.Equal(("Sync worker", Sam, false), (result.Value.Applied!.Project.Name, result.Value.Applied.Project.LeadId, result.Value.Applied.AlreadyApplied));
        Assert.Equal(new LinearProjectWrite("linear.project.changed", "linear:project/" + ProjectId, ClientId: null, "description,lead,targetDate"), Assert.Single(_recorder.Projects));
    }

    [Fact]
    public async Task An_edit_Linear_already_holds_sends_nothing_even_when_the_opened_value_is_old()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        using var entered = Owner();

        var result = await Change("""{"name":"Sync worker","lead":"joi example"}""", """{"name":"Sync"}""");

        Assert.True(result.Value.Applied!.AlreadyApplied);
        Assert.DoesNotContain(_writes.Calls, static c => c.Method == "ChangeProject");
        Assert.Empty(_recorder.Projects);
    }

    [Fact]
    public async Task An_opened_value_Linear_changed_since_is_a_conflict_and_nothing_is_sent()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        using var entered = Owner();

        var result = await Change("""{"name":"Sync v2"}""", """{"name":"Sync","targetDate":"2026-02-27"}""");

        Assert.Null(result.Value.Applied);
        var differing = Assert.Single(result.Value.Conflict!.Fields);
        Assert.Equal(("name", "Sync", "Sync worker"), (differing.Field, differing.Opened.GetString(), differing.Linear.GetString()));
        Assert.DoesNotContain(_writes.Calls, static c => c.Method == "ChangeProject");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"state":"started"}""")]
    [InlineData("""{"name":null}""")]
    [InlineData("""{"description":3}""")]
    [InlineData("""{"lead":" "}""")]
    [InlineData("""{"startDate":"soon"}""")]
    public async Task An_edit_with_no_field_an_unknown_one_or_a_wrong_value_is_refused_before_Linear_is_read(string set)
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        using var entered = Owner();

        var result = await Change(set);

        Assert.Equal("SND-CLI-003", result.Error.Code);
        Assert.Empty(_writes.Calls);
    }

    [Fact]
    public async Task An_edit_of_a_project_Linear_has_not_in_the_teams_is_005()
    {
        using var entered = Owner();

        Assert.Equal("SND-LINEAR-005", (await Change("""{"name":"x"}""")).Error.Code);
    }

    [Fact]
    public async Task An_edit_nobody_confirmed_is_011_and_records_nothing()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        _writes.Next(new LinearProjectWriteUnknown());
        using var entered = Owner();

        Assert.Equal("SND-LINEAR-011", (await Change("""{"name":"x"}""")).Error.Code);
        Assert.Empty(_recorder.Projects);
    }

    [Fact]
    public async Task An_update_answers_with_Linears_row_and_is_recorded_by_its_client_id()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        using var entered = Owner();

        var result = await Update(health: "offTrack");

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var sent = Assert.Single(_writes.Calls);   // a Linear id costs no read of its own: Context reads the project itself
        Assert.Equal(("PostProjectUpdate", "offTrack", ClientId), (sent.Method, sent.Update!.Health, sent.Update.ClientId.Value));
        Assert.Equal(("linear:project/" + ProjectId, ClientId, "offTrack", null), (result.Value.Project, result.Value.Update.Id, result.Value.Update.Health, result.Value.Warning));
        Assert.Equal(new LinearProjectWrite("linear.project.update.posted", "linear:project/" + ProjectId, ClientId, Fields: null), Assert.Single(_recorder.Projects));
    }

    [Fact]
    public async Task An_update_the_store_missed_says_013_and_one_nobody_confirmed_is_011()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        using var entered = Owner();
        _writes.Next(new LinearProjectUpdatePosted(new LinearProjectUpdateRow(ExternalId.From(ClientId), ExternalId.From(ProjectId), "onTrack", "b", ExternalId.From(Joi), FakeContextLinearProjectWrites.Now), Stored: false) { FoundOnReread = true });
        _writes.Next(new LinearProjectWriteUnknown());

        var late = await Update();
        var unknown = await Update();

        Assert.Equal(("SND-LINEAR-013", true), (late.Value.Warning, late.Value.Slow));
        Assert.Equal("SND-LINEAR-011", unknown.Error.Code);
        _ = Assert.Single(_recorder.Projects);
    }

    [Fact]
    public async Task An_update_by_the_id_of_a_url_is_posted_on_the_projects_own_id()
    {
        const string Slug = "0a1b2c3d4e5f";
        _writes.SetLive(LinearProjectWriteScenarios.Live() with { Id = ExternalId.From(Slug) });
        using var entered = Owner();

        _ = await Update(Slug);

        Expect.Sequence(["LiveProject", "PostProjectUpdate"], _writes.Calls.Select(static c => c.Method));
    }

    [Fact]
    public async Task A_create_the_ledger_could_not_record_is_applied_with_a_warning_so_nobody_sends_it_twice()
    {
        _recorder.Failing = SindriErrors.NotRunning.With("the control plane doesn't hold the lease");
        using var entered = Owner();

        var result = await Create(new CreateLinearProjectRequest(ClientId, "Billing", ["ENG"]));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(("applied", "linear:project/" + ClientId, "SND-API-001"), (result.Value.Outcome, result.Value.Project.Project, result.Value.Warning));
    }

    [Fact]
    public async Task An_edit_the_ledger_could_not_record_is_applied_with_a_warning()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        _recorder.Failing = SindriErrors.NotRunning.With("the control plane doesn't hold the lease");
        using var entered = Owner();

        var result = await Change("""{"name":"Sync v2"}""");

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(("applied", "Sync v2", "SND-API-001"), (result.Value.Applied!.Outcome, result.Value.Applied.Project.Name, result.Value.Applied.Warning));
    }

    [Fact]
    public async Task An_update_the_ledger_could_not_record_is_applied_with_a_warning_so_nobody_posts_it_twice()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        _recorder.Failing = SindriErrors.NotRunning.With("the control plane doesn't hold the lease");
        using var entered = Owner();

        var result = await Update();

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(("applied", ClientId, "SND-API-001"), (result.Value.Outcome, result.Value.Update.Id, result.Value.Warning));
    }

    [Fact]
    public async Task A_caller_that_hangs_up_never_cancels_the_record_of_a_write_Linear_took()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        using var entered = Owner();
        Assert.True(Token.CanBeCanceled);   // the services get a token a caller could cancel

        _ = await Create(new CreateLinearProjectRequest(ClientId, "Billing", ["ENG"]));
        _ = await Change("""{"name":"Sync v2"}""");
        _ = await Update();

        Expect.Sequence([false, false, false], _recorder.ProjectsCancellable);
    }

    [Theory]
    [InlineData(Joi)]
    [InlineData("u-left")]    // the lead left the team, so no lookup names them
    public async Task An_opened_lead_that_is_still_Linears_is_no_conflict(string lead)
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live() with { LeadId = ExternalId.From(lead) });
        using var entered = Owner();

        var result = await Change("""{"lead":"Sam Lee"}""", $$"""{"lead":"{{lead}}"}""");

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Null(result.Value.Conflict);
        Assert.Equal(Sam, result.Value.Applied!.Project.LeadId);
    }

    [Theory]
    [InlineData(Joi, Sam)]             // somebody else leads it now
    [InlineData(null, Joi)]            // nobody leads it now
    [InlineData(OtherSam, Sam)]        // a member with the same name leads it now
    [InlineData(OtherSam, "Sam Lee")]  // a name can't tell the two apart, so it never counts as unchanged
    [InlineData("u-new", "u-left")]    // the lookups know neither of them
    public async Task An_opened_lead_that_is_not_Linears_is_a_conflict(string? liveLead, string opened)
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live() with { LeadId = liveLead is null ? null : ExternalId.From(liveLead), TeamKeys = ["DUP"] });
        using var entered = Owner();

        var result = await Change("""{"name":"x"}""", $$"""{"lead":"{{opened}}"}""");

        Assert.Equal("lead", Assert.Single(result.Value.Conflict!.Fields).Field);
        Assert.DoesNotContain(_writes.Calls, static c => c.Method == "ChangeProject");
    }

    // why: an opened text is Linear's own, read live (#5489), so one that differs from Linear's only by what Sindri's ingest clean drops is still somebody's change
    [Theory]
    [InlineData("Read [the plan](https://docs.example/plan-v2) first.", "Read [the plan](https://docs.example/plan) first.")]   // a teammate changed only the link's address
    [InlineData("Read [the plan](https://docs.example/plan) first.", "Read the plan first.")]   // a teammate put a link around the words
    [InlineData("Read the plan first. <!-- ask Sam -->", "Read the plan first.")]   // a teammate left a hidden note
    public async Task An_opened_description_that_differs_from_Linears_only_in_what_the_ingest_clean_drops_is_a_conflict(string live, string opened)
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live() with { Description = live });
        using var entered = Owner();

        var result = await Change("""{"description":"Done."}""", JsonSerializer.Serialize(new Dictionary<string, string>(StringComparer.Ordinal) { ["description"] = opened }));

        var differing = Assert.Single(result.Value.Conflict!.Fields);
        Assert.Equal(("description", opened, live), (differing.Field, differing.Opened.GetString(), differing.Linear.GetString()));
        Assert.DoesNotContain(_writes.Calls, static c => c.Method == "ChangeProject");
    }

    [Theory]
    [InlineData("startDate", "2026-01-04", "2026-01-05")]
    [InlineData("startDate", null, "2026-01-05")]
    [InlineData("targetDate", "2026-02-26", "2026-02-27")]
    public async Task An_opened_date_that_is_not_Linears_is_a_conflict(string field, string? opened, string linear)
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        using var entered = Owner();

        var result = await Change("{\"" + field + "\":\"2026-04-01\"}", "{\"" + field + "\":" + (opened is null ? "null" : "\"" + opened + "\"") + "}");

        var differing = Assert.Single(result.Value.Conflict!.Fields);
        Assert.Equal((field, opened, linear), (differing.Field, differing.Opened.GetString(), differing.Linear.GetString()));
        Assert.DoesNotContain(_writes.Calls, static c => c.Method == "ChangeProject");
    }

    [Fact]
    public async Task An_opened_description_whose_words_Linear_changed_is_a_conflict_with_Linears_own_text()
    {
        const string Live = "Read [the new plan](https://docs.example/plan) first.";
        _writes.SetLive(LinearProjectWriteScenarios.Live() with { Description = Live });
        using var entered = Owner();

        var result = await Change("""{"description":"Done."}""", """{"description":"Read the plan first."}""");

        var differing = Assert.Single(result.Value.Conflict!.Fields);
        Assert.Equal(("description", "Read the plan first.", Live), (differing.Field, differing.Opened.GetString(), differing.Linear.GetString()));
        Assert.DoesNotContain(_writes.Calls, static c => c.Method == "ChangeProject");
    }

    [Fact]
    public async Task The_ledger_recorder_appends_the_project_key_and_the_fields_under_the_owners_actor()
    {
        _ = await _slice.HoldLease();
        using var entered = Owner();
        var recorder = new LedgerLinearWriteRecorder(_slice.Store, _slice.Held, _slice.Events, _slice.Callers);

        var failed = await recorder.RecordProject(new LinearProjectWrite("linear.project.changed", "linear:project/p1", ClientId: null, "name"), Token);

        Assert.Null(failed);
        var recorded = Assert.Single(_slice.Store.Events);
        Assert.Equal($"linear.project.changed:linear:project/p1:{_slice.Callers.Current!.CommandId.Value}", recorded.IdempotencyKey);
        Assert.StartsWith("human:", recorded.Envelope.Actor, StringComparison.Ordinal);
        Assert.Equal(new Core.Events.LinearProjectWriteRecorded("linear:project/p1", "name"), _slice.Events.Payload<Core.Events.LinearProjectWriteRecorded>(recorded).Value);
    }
}
