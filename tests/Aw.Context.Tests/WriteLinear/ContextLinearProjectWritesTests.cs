using System.Text.Json;
using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Features.WriteLinear;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Records;
using Aw.Kernel;

namespace Aw.Context.Tests.WriteLinear;

/// <summary>The project writes' outcomes over hand-written ports, the ones a fake Linear can't be made to give (issue 4980): the re-read after no answer, a store that fails after Linear took the update, and errors passed through.</summary>
[Trait("Lane", "unit")]
public sealed class ContextLinearProjectWritesTests
{
    private static readonly ExternalId _projectId = ExternalId.From("project-1");
    private static readonly LinearClientId _clientId = LinearClientId.Parse("0f8fad5b-d9cb-469f-a165-70867728950e").Value;
    private static readonly JsonElement _linear = JsonDocument.Parse("""{"sources":{"linear":{"url":"http://127.0.0.1:9/graphql","teams":["ENG"],"token":"env:LINEAR_KEY"}}}""").RootElement.Clone();
    private static readonly JsonElement _noLinear = JsonDocument.Parse("""{"sources":{}}""").RootElement.Clone();

    private readonly ScriptedWrites _writes = new();
    private readonly ScriptedReads _reads = new();
    private readonly FakeLinearProjectUpdateStore _store = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ContextLinearProjectWrites Facade(ILinearProjectUpdateStore? store = null) => new(_writes, _reads, store ?? _store, new FakeScrubberFactory());

    private static ContextScope Human(JsonElement? settings = null) => new(settings ?? _linear, [], new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Cli));

    private static LinearProjectView Project(string name = "Retry budget", string? description = null) =>
        new(_projectId, name, description, Url: null, "started", LeadId: null, StartDate: null, TargetDate: null, ["ENG"], new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    private static LinearProjectUpdateRow Row(ExternalId? project = null) =>
        new(ExternalId.From(_clientId.Value), project ?? _projectId, "onTrack", "Fine", ExternalId.From("user-1"), new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    private static LinearProjectChange Rename(string name) => new(Name: LinearFieldChange.Set(name));

    private static LinearProjectUpdateDraft Fine => new("onTrack", "Fine", _clientId);

    [Fact]
    public async Task A_team_projects_name_and_lead_name_are_cleaned()
    {
        _reads.Team = new LinearTeamProjects([new LinearTeamProject(_projectId, "Retry  budget", "started", Url: null, "Ada <!-- note --> Fixture")], More: false);

        var listed = await Facade().TeamProjects("ENG", Human(), Ct);

        var project = Assert.Single(listed.Value.Projects);
        Assert.Equal(("Retry budget", "Ada Fixture"), (project.Name, project.LeadName));
    }

    [Fact]
    public async Task A_profile_without_linear_is_SND_CONTEXT_002_and_nothing_is_read_or_sent()
    {
        var result = await Facade().ChangeProject(_projectId, Rename("New"), Human(_noLinear), Ct);

        Assert.Equal("SND-CONTEXT-002", result.Error.Code);
        Assert.Empty(_reads.Calls);
        Assert.Empty(_writes.Calls);
    }

    [Fact]
    public async Task An_unreachable_linear_on_the_first_read_is_010_and_nothing_is_sent()
    {
        _reads.Projects.Enqueue(ContextErrors.SourceUnavailable.With("down"));

        var result = await Facade().PostProjectUpdate(_projectId, Fine, Human(), Ct);

        Assert.Equal("SND-LINEAR-010", result.Error.Code);
        Assert.Empty(_writes.Calls);
    }

    [Fact]
    public async Task An_edit_with_no_answer_is_applied_only_when_the_re_read_has_every_sent_value()
    {
        _writes.Project = LinearHubErrors.NoAnswer.With("timeout");
        _reads.Projects.Enqueue(Results.Success<LinearProjectView?>(Project()));
        _reads.Projects.Enqueue(Results.Success<LinearProjectView?>(Project("New")));
        var applied = await Facade().ChangeProject(_projectId, Rename("New"), Human(), Ct);

        _reads.Projects.Enqueue(Results.Success<LinearProjectView?>(Project()));
        _reads.Projects.Enqueue(Results.Success<LinearProjectView?>(Project("Old")));
        var unknown = await Facade().ChangeProject(_projectId, Rename("New"), Human(), Ct);

        Assert.True(Assert.IsType<LinearProjectWriteApplied>(applied.Value).FoundOnReread);
        _ = Assert.IsType<LinearProjectWriteUnknown>(unknown.Value);
    }

    [Fact]
    public async Task A_description_cleared_with_no_answer_is_applied_when_the_re_read_has_none()
    {
        _writes.Project = LinearHubErrors.NoAnswer.With("timeout");
        _reads.Projects.Enqueue(Results.Success<LinearProjectView?>(Project(description: "Old words")));
        _reads.Projects.Enqueue(Results.Success<LinearProjectView?>(Project()));

        var result = await Facade().ChangeProject(_projectId, new LinearProjectChange(Description: LinearFieldChange.Set<string?>(value: null)), Human(), Ct);

        _ = Assert.IsType<LinearProjectWriteApplied>(result.Value);
    }

    [Fact]
    public async Task A_refused_create_whose_client_id_is_not_there_keeps_linears_refusal()
    {
        _writes.Project = LinearHubErrors.Rejected.With("Linear said no: name is taken. Nothing was changed.");
        _reads.Projects.Enqueue(Results.Success<LinearProjectView?>(value: null));

        var result = await Facade().CreateProject(new LinearProjectDraft("Q3", [ExternalId.From("team-1")]), _clientId, Human(), Ct);

        Assert.Equal(("SND-LINEAR-015", "Linear said no: name is taken. Nothing was changed."), (result.Error.Code, result.Error.Message));
    }

    [Fact]
    public async Task A_refused_edit_is_not_re_read()
    {
        _writes.Project = LinearHubErrors.Rejected.With("no");
        _reads.Projects.Enqueue(Results.Success<LinearProjectView?>(Project()));

        var result = await Facade().ChangeProject(_projectId, Rename("New"), Human(), Ct);

        Assert.Equal("SND-LINEAR-015", result.Error.Code);
        _ = Assert.Single(_reads.Calls);
    }

    [Fact]
    public async Task An_update_the_re_read_finds_on_another_project_is_unknown_and_not_stored()
    {
        _writes.Update = LinearHubErrors.NoAnswer.With("timeout");
        _reads.Projects.Enqueue(Results.Success<LinearProjectView?>(Project()));
        _reads.Update = Results.Success<LinearProjectUpdateRow?>(Row(ExternalId.From("project-2")));

        var result = await Facade().PostProjectUpdate(_projectId, Fine, Human(), Ct);

        _ = Assert.IsType<LinearProjectWriteUnknown>(result.Value);
        Assert.Equal(0, _store.Puts);
    }

    [Fact]
    public async Task An_update_linear_took_is_posted_even_when_the_store_fails()
    {
        _writes.Update = Row();
        _reads.Projects.Enqueue(Results.Success<LinearProjectView?>(Project()));

        var result = await Facade(new BrokenStore()).PostProjectUpdate(_projectId, Fine, Human(), Ct);

        var posted = Assert.IsType<LinearProjectUpdatePosted>(result.Value);
        Assert.False(posted.Stored);
        Assert.Equal(Row(), posted.Update);
    }

    private sealed class ScriptedWrites : ILinearProjectWrites
    {
        public List<string> Calls { get; } = [];

        public Result<LinearProjectView> Project { get; set; } = LinearHubErrors.NoAnswer.With("not scripted");

        public Result<LinearProjectUpdateRow> Update { get; set; } = LinearHubErrors.NoAnswer.With("not scripted");

        public ValueTask<Result<LinearProjectView>> CreateProject(LinearSettings settings, LinearProjectDraft draft, LinearClientId clientId, CancellationToken cancellationToken) => Sent("create", Project);

        public ValueTask<Result<LinearProjectView>> UpdateProject(LinearSettings settings, ExternalId projectId, LinearProjectChange change, CancellationToken cancellationToken) => Sent("update:" + projectId.Value, Project);

        public ValueTask<Result<LinearProjectUpdateRow>> CreateProjectUpdate(LinearSettings settings, ExternalId projectId, LinearProjectUpdateDraft update, CancellationToken cancellationToken) => Sent("post:" + projectId.Value, Update);

        private ValueTask<Result<T>> Sent<T>(string call, Result<T> answer)
        {
            Calls.Add(call);
            return ValueTask.FromResult(answer);
        }
    }

    private sealed class ScriptedReads : ILinearProjectLiveReads
    {
        public List<string> Calls { get; } = [];

        public Queue<Result<LinearProjectView?>> Projects { get; } = new();

        public Result<LinearProjectUpdateRow?> Update { get; set; } = Results.Success<LinearProjectUpdateRow?>(value: null);

        public ValueTask<Result<LinearProjectView?>> Project(LinearSettings settings, ExternalId projectId, CancellationToken cancellationToken)
        {
            Calls.Add(projectId.Value);
            return ValueTask.FromResult(Projects.Dequeue());
        }

        public LinearTeamProjects? Team { get; set; }

        public ValueTask<Result<LinearTeamProjects?>> TeamProjects(LinearSettings settings, string team, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Team));

        public ValueTask<Result<LinearProjectUpdateRow?>> ProjectUpdate(LinearSettings settings, ExternalId updateId, CancellationToken cancellationToken)
        {
            Calls.Add(updateId.Value);
            return ValueTask.FromResult(Update);
        }
    }

    private sealed class BrokenStore : ILinearProjectUpdateStore
    {
        public ValueTask<Result<Unit>> Put(LinearProjectUpdateRow update, CancellationToken cancellationToken) => ValueTask.FromResult<Result<Unit>>(ContextErrors.StoreUnavailable.With("disk full"));

        public ValueTask<Result<IReadOnlyList<LinearProjectUpdateRow>>> ForProject(ExternalId projectId, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
