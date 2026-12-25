using System.Text.Json.Nodes;
using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Tests.Map;
using Aw.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Context.Tests.Linear;

/// <summary>The cheap reads behind the Linear list, over the real store and feed catalog: the Linear feed's own progress row (the same one the full progress read gives), who the key belongs to, and the titles of named projects.</summary>
[Trait("Lane", "integration")]
public sealed class LinearSourceReadsTests : IAsyncLifetime
{
    private LinearHubWorld _world = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ExternalId Launch => ExternalId.From(_world.Linear.ProjectId("Launch"));

    public async ValueTask InitializeAsync() =>
        _world = await LinearHubWorld.Start(static seed => seed.Team("ENG").Member("Ada Fixture").Project("Launch").Issue("ENG", "First issue"));

    public ValueTask DisposeAsync() => _world.DisposeAsync();

    private async Task<T> Ask<T>(Func<IContextEngine, ValueTask<Result<T>>> call)
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var result = await call(scope.ServiceProvider.GetRequiredService<IContextEngine>());
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : "");
        return result.Value;
    }

    // The row the full read gives for Linear, and the one the cheap read gives.
    private async Task<(SourceProgress? Full, SourceProgress? Own)> Rows(ContextScope scope) =>
        ((await Ask(e => e.Progress(scope, Ct))).FirstOrDefault(static p => p.Source == LinearSourceIds.Issues), await Ask(e => e.LinearProgress(scope, Ct)));

    [Theory]
    [InlineData("never ticked")]
    [InlineData("ticked")]
    [InlineData("failing")]
    [InlineData("re-reading")]
    public async Task The_linear_row_is_the_one_the_full_progress_read_gives(string standing)
    {
        var ticked = !string.Equals(standing, "never ticked", StringComparison.Ordinal);
        var failing = string.Equals(standing, "failing", StringComparison.Ordinal);
        var rereading = string.Equals(standing, "re-reading", StringComparison.Ordinal);
        if (ticked)
        {
            _ = await _world.Tick();
        }

        if (failing || rereading)
        {
            _world.Sql(failing
                ? "UPDATE source_cursor SET last_error = 'SND-CONTEXT-010' WHERE source = 'linear' AND repo = 'records'"
                : "UPDATE source_cursor SET phase = 'recent' WHERE source = 'linear' AND repo = 'records'");
        }

        var (full, own) = await Rows(_world.Scope);

        Assert.NotNull(own);
        Assert.Equal(full, own);
        Assert.Equal(!ticked, own.LastSync is null);
        Assert.Equal(failing ? "SND-CONTEXT-010" : null, own.LastCode);
        Assert.Equal(rereading ? 1 : null, own.ReReading);
    }

    [Fact]
    public async Task There_is_no_linear_row_without_linear_in_the_profile_or_without_a_repo_in_scope()
    {
        var noLinear = await Rows(_world.Scope with { Settings = MapWorld.HumanWith("{}").Settings });
        var noRepo = await Rows(_world.Scope with { Repos = [] });

        Assert.Equal((null, null), noLinear);
        Assert.Equal((null, null), noRepo);
    }

    [Fact]
    public async Task The_viewer_is_the_owner_the_projects_read_names_and_null_before_the_first_tick()
    {
        var before = await Ask(static e => e.LinearViewer(Ct));
        Assert.Null((await _world.Tick(LinearSourceIds.Projects)).Code);
        var after = await Ask(static e => e.LinearViewer(Ct));
        var projects = await Ask(e => e.Projects(new([]), _world.Scope, Ct));

        Assert.Null(before);
        _ = Assert.NotNull(after);
        Assert.Equal(projects.Owner, after);
    }

    [Fact]
    public async Task A_named_project_gives_its_title_and_one_that_is_unknown_withheld_or_removed_is_left_out()
    {
        Assert.Null((await _world.Tick(LinearSourceIds.Projects)).Code);
        var unknown = ExternalId.From("00000000-0000-4000-8000-0000000000ff");

        var titles = await Ask(e => e.ProjectTitles([Launch, Launch, unknown, ExternalId.From("not-a-uuid")], _world.Scope, Ct));
        _world.Sql("UPDATE source_record SET blocked = 1 WHERE kind = 'project'");
        var withheld = await Ask(e => e.ProjectTitles([Launch], _world.Scope, Ct));
        _world.Sql("UPDATE source_record SET blocked = 0, removed_at = synced_at WHERE kind = 'project'");
        var removed = await Ask(e => e.ProjectTitles([Launch], _world.Scope, Ct));

        Assert.Equal([KeyValuePair.Create(Launch, "Launch")], titles);
        Assert.Empty(withheld);
        Assert.Empty(removed);
    }

    [Fact]
    public async Task A_session_gets_no_title_it_may_not_see()
    {
        Assert.Null((await _world.Tick(LinearSourceIds.Projects)).Code);
        var profile = JsonNode.Parse(_world.Scope.Settings!.Value.GetRawText())!;
        profile["sources"]!["linear"]!["teams"] = new JsonArray("OPS");   // the project is ENG's
        var mapped = _world.Scope with { Caller = new ContextCaller(ContextCallerKind.Session, ContextRepoName.From("split-panes"), ContextClient.Mcp) };
        var unmapped = mapped with { Caller = new ContextCaller(ContextCallerKind.Session, ContextRepoName.From("other"), ContextClient.Mcp) };

        var seen = await Ask(e => e.ProjectTitles([Launch], mapped, Ct));
        var unseen = await Ask(e => e.ProjectTitles([Launch], mapped with { Settings = MapWorld.HumanWith(profile.ToJsonString()).Settings }, Ct));
        await using var read = _world.Provider.CreateAsyncScope();
        var refused = await read.ServiceProvider.GetRequiredService<IContextEngine>().ProjectTitles([Launch], unmapped, Ct);

        Assert.Equal([KeyValuePair.Create(Launch, "Launch")], seen);
        Assert.Empty(unseen);
        Assert.True(refused.IsError);
        Assert.Equal(ContextErrors.UnknownAnchor.Code, refused.Error.Code);
    }
}
