using System.Globalization;
using Aw.Context.Core.Linear;
using Aw.Context.Testing.Linear;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Context.Tests.Linear;

/// <summary>The open issues assigned to the key's user, read over the stateful fake Linear: every page, every team, open states only, by stable ids.</summary>
[Trait("Lane", "integration")]
public sealed class LinearAssignmentsTests : IAsyncLifetime
{
    private const int Many = 120;

    private LinearHubWorld _world = null!;
    private ILinearAssignments _reads = null!;
    private LinearSettings _settings = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _world = await LinearHubWorld.Start(static seed =>
        {
            _ = seed.Team("ENG").Team("OPS");
            for (var i = 0; i < Many; i++)
            {
                _ = seed.Issue("ENG", string.Create(CultureInfo.InvariantCulture, $"Mine {i}"), new FakeLinearIssueSeed { State = "In Progress", Assignee = "Fixture Viewer" });
            }

            _ = seed.Issue("OPS", "Mine elsewhere", new FakeLinearIssueSeed { State = "Todo", Assignee = "Fixture Viewer" })
                .Issue("ENG", "Finished", new FakeLinearIssueSeed { State = "Done", Assignee = "Fixture Viewer" })
                .Issue("ENG", "Nobody's");
        });
        _reads = _world.Provider.GetRequiredService<ILinearAssignments>();
        _settings = LinearSettings.Create(_world.Linear.Url.ToString(), "env:" + LinearHubWorld.KeyName, ["ENG"]).Value;
    }

    public ValueTask DisposeAsync() => _world.DisposeAsync();

    [Fact]
    public async Task Every_page_of_the_viewers_open_issues_is_read_across_teams()
    {
        var read = await _reads.Open(_settings, Ct);

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : "");
        var set = read.Value;
        Assert.Equal(Many + 1, set.Issues.Count);
        Assert.Contains(set.Issues, static i => i.Identifier.StartsWith("OPS-", StringComparison.Ordinal));
        Assert.DoesNotContain(set.Issues, static i => string.Equals(i.Title, "Finished", StringComparison.Ordinal) || string.Equals(i.Title, "Nobody's", StringComparison.Ordinal));
        Assert.NotEqual(set.Viewer, set.Workspace);
        Assert.NotEmpty(set.WorkspaceKey);
    }

    [Fact]
    public async Task A_refused_key_is_an_error_and_never_an_empty_list()
    {
        _world.Linear.Switches.RevokeKey = true;

        var read = await _reads.Open(_settings, Ct);

        Assert.True(read.IsError);
    }
}
