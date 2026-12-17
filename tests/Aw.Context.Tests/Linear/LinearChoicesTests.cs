using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;
using Aw.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Context.Tests.Linear;

/// <summary>The Linear filters' choices end to end (issue 5257): a tick over the stateful fake Linear, the real store, and the one owner-only read the Work page's filters are filled from.</summary>
[Trait("Lane", "integration")]
public sealed class LinearChoicesTests : IAsyncLifetime
{
    private LinearHubWorld _world = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        _world = await LinearHubWorld.Start(static seed => seed
            .Team("ENG", "Engineering").Team("OPS")
            .Member("Ada Fixture")
            .Project("Launch", ["ENG"], "Ada Fixture").Project("Billing", ["ENG", "OPS"])
            .Initiative("Growth", ["Billing"], owner: "Ada Fixture").Initiative("Checkout", ["Launch"], "Growth")
            .Issue("ENG", "Ship it", new FakeLinearIssueSeed { Project = "Launch" }));

    public ValueTask DisposeAsync() => _world.DisposeAsync();

    private async Task<Result<T>> Call<T>(Func<IContextEngine, ValueTask<Result<T>>> call)
    {
        await using var provider = _world.Provider.CreateAsyncScope();
        return await call(provider.ServiceProvider.GetRequiredService<IContextEngine>());
    }

    private async Task<LinearFilterChoices> Choices()
    {
        var read = await Call(e => e.IssueChoices(_world.Scope, Ct));
        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : null);
        return read.Value;
    }

    [Fact]
    public async Task A_tick_fills_the_choices_of_the_profiles_teams_the_projects_and_the_initiatives()
    {
        _ = await _world.Tick();

        var choices = await Choices();

        Assert.Equal("fixture", choices.WorkspaceUrlKey);
        Assert.Equal(("ENG", "Engineering"), (Assert.Single(choices.Teams).TeamKey, choices.Teams[0].Name));
        Assert.Equal(["Billing", "Launch"], choices.Projects.Select(static p => p.Name), StringComparer.Ordinal);
        Assert.Equal(2, choices.Projects[0].TeamIds.Count);
        Assert.Equal(_world.Linear.MemberId("Ada Fixture"), choices.Projects[1].LeadId?.Value);
        Assert.Equal(["Checkout", "Growth"], choices.Initiatives.Select(static i => i.Name), StringComparer.Ordinal);
        Assert.Equal(_world.Linear.InitiativeId("Growth"), choices.Initiatives[0].ParentId?.Value);
        Assert.All(choices.Parts, static p => Assert.Equal((LinearHubWorld.Now, null), (p.SyncedAt, p.Code)));
    }

    [Fact]
    public async Task Before_the_first_tick_the_profiles_team_is_offered_with_empty_lists()
    {
        var choices = await Choices();

        var team = Assert.Single(choices.Teams);
        Assert.Equal("ENG", team.TeamKey);
        Assert.Null(team.TeamId);
        Assert.Empty(team.States);
        Assert.Empty(choices.Projects);
    }

    [Fact]
    public async Task A_session_is_refused()
    {
        var session = _world.Scope with { Caller = new ContextCaller(ContextCallerKind.Session, ContextRepoName.From("split-panes"), ContextClient.Mcp) };

        var refused = await Call(e => e.IssueChoices(session, Ct));

        Assert.True(refused.IsError);
        Assert.Equal(ContextErrors.SessionsDisabled.Code, refused.Error.Code);
    }

    [Fact]
    public async Task Initiatives_linear_does_not_answer_keep_their_last_rows_and_carry_the_code()
    {
        _ = await _world.Tick();
        _world.OnRequest = static body =>
        {
            if (body.Contains("initiatives(", StringComparison.Ordinal))
            {
                throw new HttpRequestException("the fake line is cut");
            }
        };

        var row = await _world.Tick();

        var choices = await Choices();
        Assert.Null(row.Code);
        Assert.Equal(2, choices.Initiatives.Count);
        Assert.Equal(ContextErrors.SourceUnavailable.Code, choices.Parts.Single(static p => p.Part == LinearLookupPart.Initiatives).Code);
        Assert.Null(choices.Parts.Single(static p => p.Part == LinearLookupPart.Projects).Code);
    }

    [Fact]
    public async Task An_initiative_filter_ends_when_initiatives_are_each_others_parent()
    {
        _ = await _world.Tick();
        var growth = ExternalId.From(_world.Linear.InitiativeId("Growth"));
        var checkout = ExternalId.From(_world.Linear.InitiativeId("Checkout"));
        var launch = ExternalId.From(_world.Linear.ProjectId("Launch"));
        var store = _world.Provider.GetRequiredService<ILinearLookupStore>();
        var stored = await store.ReplaceInitiatives(
            [new LinearLookupInitiative(growth, "Growth", "Active", OwnerId: null, checkout, []), new LinearLookupInitiative(checkout, "Checkout", "Active", OwnerId: null, growth, [launch])], LinearHubWorld.Now, Ct);
        Assert.True(stored.IsSuccess, stored.IsError ? stored.Error.Message : null);

        var page = await Call(e => e.IssueList(new LinearIssueFilter { Initiative = growth }, after: null, _world.Scope, Ct));

        Assert.Equal("ENG-1", Assert.Single(page.Value.Issues).Fields.Identifier);
    }
}
