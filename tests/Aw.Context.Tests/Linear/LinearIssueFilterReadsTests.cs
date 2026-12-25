using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Context.Tests.Linear;

/// <summary>The state, priority, label and initiative filters run in the store's SQL, ahead of the page's limit (issue 5257): a match older than 200 other issues is found, and the count agrees with the list.</summary>
/// <param name="fixture">The synced world the tests share; none of them writes to it.</param>
[Trait("Lane", "integration")]
public sealed class LinearIssueFilterReadsTests(LinearIssueFilterFixture fixture) : IClassFixture<LinearIssueFilterFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<T> Facade<T>(Func<IContextEngine, ValueTask<Result<T>>> call)
    {
        await using var scope = fixture.World.Provider.CreateAsyncScope();
        var result = await call(scope.ServiceProvider.GetRequiredService<IContextEngine>());
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : "");
        return result.Value;
    }

    private async Task OnlyTheOldest(LinearIssueFilter filter)
    {
        var page = await Facade(e => e.IssueList(filter, after: null, fixture.World.Scope, Ct));
        var counts = await Facade(e => e.IssueCounts(filter, fixture.World.Scope, Ct));

        Assert.Equal("ENG-1", Assert.Single(page.Issues).Fields.Identifier);
        Assert.Null(page.Next);
        Assert.Equal(1, counts.Total);
    }

    [Fact]
    public async Task The_oldest_issue_is_past_the_largest_page_with_no_filter()
    {
        var page = await Facade(e => e.IssueList(new LinearIssueFilter(Limit: LinearIssueFilter.MaxLimit), after: null, fixture.World.Scope, Ct));

        Assert.Equal(LinearIssueFilter.MaxLimit, page.Issues.Count);
        Assert.DoesNotContain(page.Issues, static i => string.Equals(i.Fields.Identifier, "ENG-1", StringComparison.Ordinal));
    }

    [Fact]
    public Task A_state_match_past_row_200_is_found() => OnlyTheOldest(new LinearIssueFilter { State = ExternalId.From(fixture.World.Linear.StateId("ENG", "In Progress")) });

    [Fact]
    public Task A_priority_match_past_row_200_is_found() => OnlyTheOldest(new LinearIssueFilter { Priority = 1 });

    [Fact]
    public Task A_label_match_past_row_200_is_found() => OnlyTheOldest(new LinearIssueFilter { Label = ExternalId.From(fixture.World.Linear.LabelId("bug")) });

    [Fact]
    public Task An_initiative_match_past_row_200_is_found() => OnlyTheOldest(new LinearIssueFilter { Initiative = ExternalId.From(fixture.World.Linear.InitiativeId("Checkout")) });

    [Fact]
    public Task A_parent_initiative_covers_the_projects_of_its_children() => OnlyTheOldest(new LinearIssueFilter { Initiative = ExternalId.From(fixture.World.Linear.InitiativeId("Growth")) });

    [Fact]
    public async Task Filters_that_no_issue_meets_together_find_none()
    {
        var page = await Facade(e => e.IssueList(new LinearIssueFilter { Priority = 3, Label = ExternalId.From(fixture.World.Linear.LabelId("bug")) }, after: null, fixture.World.Scope, Ct));

        Assert.Empty(page.Issues);
    }
}
