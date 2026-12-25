using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.Map;
using Aw.Kernel;

namespace Aw.Context.Tests.SyncSources;

/// <summary>
/// The lookups step of the Linear issue feed's tick stores the teams, the projects and the initiatives as three parts (issue 5257): one that fails keeps its last rows and its code and doesn't stop the others, and another workspace's key
/// clears the old rows before new ones are written.
/// </summary>
[Trait("Lane", "unit")]
public sealed class TickChoicesTests
{
    private static readonly ExternalId _eng = ExternalId.From("team-eng");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static LinearTeamLookups Team(ExternalId id, string key) => new(id, key, [], [], [], [], key, SyncedAt: null);

    private static LinearLookupProject Project(string name) => new(ExternalId.From("project-" + name), name, "started", LeadId: null, [_eng]);

    private static LinearLookupInitiative Initiative(string name) => new(ExternalId.From("initiative-" + name), name, "Active", OwnerId: null, ParentId: null, [ExternalId.From("project-Launch")]);

    private static MapWorld Rig()
    {
        var world = new MapWorld(feeds: new FakeRecordFeedCatalog(new FakeRecordFeed(LinearSourceIds.Issues, [])));
        world.Lookups.UrlKeyAnswer = Results.Success<string?>("acme");
        world.Lookups.Answer = new[] { Team(_eng, "ENG") };
        world.Lookups.ProjectsAnswer = new[] { Project("Launch") };
        world.Lookups.InitiativesAnswer = new[] { Initiative("Growth") };
        return world;
    }

    private static async Task<LinearFilterChoices> Tick(MapWorld world)
    {
        var ticked = await world.Engine.Tick(MapWorld.HumanWith("""{"sources":{"linear":{"teams":["ENG"],"token":"env:LINEAR_KEY"}}}"""), Ct);
        Assert.True(ticked.IsSuccess, ticked.IsError ? ticked.Error.Message : null);
        Assert.Null(Assert.Single(ticked.Value.Sources).Code);
        return (await world.LookupStore.Choices(Ct)).Value;
    }

    [Fact]
    public async Task A_tick_stores_the_teams_the_projects_and_the_initiatives()
    {
        using var world = Rig();

        var choices = await Tick(world);

        Assert.Equal("acme", choices.WorkspaceUrlKey);
        Assert.Equal("ENG", Assert.Single(choices.Teams).TeamKey);
        Assert.Equal("Launch", Assert.Single(choices.Projects).Name);
        Assert.Equal("Growth", Assert.Single(choices.Initiatives).Name);
        Assert.All(choices.Parts, p => Assert.Equal((world.Clock.GetUtcNow(), null), (p.SyncedAt, p.Code)));
    }

    [Theory]
    [InlineData(LinearLookupPart.Teams)]
    [InlineData(LinearLookupPart.Projects)]
    [InlineData(LinearLookupPart.Initiatives)]
    public async Task A_part_that_fails_keeps_its_rows_and_code_and_the_others_are_still_read(LinearLookupPart failing)
    {
        using var world = Rig();
        _ = await Tick(world);
        var error = ContextErrors.LinearUnexpectedReply.With("Query too complex");
        world.Lookups.Answer = failing == LinearLookupPart.Teams ? error : new[] { Team(_eng, "ENGINEERING") };
        world.Lookups.ProjectsAnswer = failing == LinearLookupPart.Projects ? error : new[] { Project("Relaunch") };
        world.Lookups.InitiativesAnswer = failing == LinearLookupPart.Initiatives ? error : new[] { Initiative("Retention") };

        var choices = await Tick(world);

        Assert.Equal(failing == LinearLookupPart.Teams ? "ENG" : "ENGINEERING", Assert.Single(choices.Teams).TeamKey);
        Assert.Equal(failing == LinearLookupPart.Projects ? "Launch" : "Relaunch", Assert.Single(choices.Projects).Name);
        Assert.Equal(failing == LinearLookupPart.Initiatives ? "Growth" : "Retention", Assert.Single(choices.Initiatives).Name);
        Assert.All(choices.Parts, p => Assert.Equal(p.Part == failing ? ContextErrors.LinearUnexpectedReply.Code : null, p.Code));
    }

    [Fact]
    public async Task After_a_rate_limit_the_next_parts_are_not_asked_and_keep_its_code()
    {
        using var world = Rig();
        _ = await Tick(world);
        world.Lookups.Answer = ContextErrors.SourceUnavailable.With("rate limited");
        world.Lookups.ProjectsAnswer = new[] { Project("Relaunch") };

        var choices = await Tick(world);

        Assert.Equal("Launch", Assert.Single(choices.Projects).Name);
        Assert.All(choices.Parts, static p => Assert.Equal(ContextErrors.SourceUnavailable.Code, p.Code));
    }

    [Fact]
    public async Task A_team_a_whole_read_no_longer_lists_is_gone()
    {
        using var world = Rig();
        world.Lookups.Answer = new[] { Team(_eng, "ENG"), Team(ExternalId.From("team-ops"), "OPS") };
        _ = await Tick(world);
        world.Lookups.Answer = new[] { Team(_eng, "ENG") };

        var choices = await Tick(world);

        Assert.Equal("ENG", Assert.Single(choices.Teams).TeamKey);
    }

    [Fact]
    public async Task Another_workspace_clears_the_old_rows_even_when_its_own_reads_fail()
    {
        using var world = Rig();
        _ = await Tick(world);
        world.Lookups.UrlKeyAnswer = Results.Success<string?>("beta");
        world.Lookups.Answer = new[] { Team(ExternalId.From("team-new"), "NEW") };
        world.Lookups.ProjectsAnswer = ContextErrors.SourceUnavailable.With("down");
        world.Lookups.InitiativesAnswer = ContextErrors.SourceUnavailable.With("down");

        var choices = await Tick(world);

        Assert.Equal("beta", choices.WorkspaceUrlKey);
        Assert.Equal("NEW", Assert.Single(choices.Teams).TeamKey);
        Assert.Empty(choices.Projects);
        Assert.Empty(choices.Initiatives);
    }

    [Fact]
    public async Task A_workspace_key_that_cannot_be_read_stops_the_step_so_two_workspaces_never_mix()
    {
        using var world = Rig();
        _ = await Tick(world);
        world.Lookups.UrlKeyAnswer = ContextErrors.LinearKeyRefused.With("revoked");
        world.Lookups.ProjectsAnswer = new[] { Project("Relaunch") };

        var choices = await Tick(world);

        Assert.Equal("acme", choices.WorkspaceUrlKey);
        Assert.Equal("Launch", Assert.Single(choices.Projects).Name);
        Assert.All(choices.Parts, static p => Assert.Equal(ContextErrors.LinearKeyRefused.Code, p.Code));
    }
}
