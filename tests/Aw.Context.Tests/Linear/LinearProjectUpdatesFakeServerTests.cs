using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Linear;
using Aw.Context.Testing.Fakes;

namespace Aw.Context.Tests.Linear;

/// <summary>
/// The project updates reader (issue 5041) through the fake Linear server, so the ProjectUpdates query and its mapping onto the store's rows are checked against the split-panes recording:
/// each update comes back with its project, health, body, author and creation time, and only for projects the profile's teams can see.
/// </summary>
[Trait("Lane", "integration")]
public sealed class LinearProjectUpdatesFakeServerTests : IAsyncDisposable
{
    private const string Prefix = "0e5a1b00-0000-4000-8000-";
    private readonly List<(FakeLinearServer Server, LinearSourceHarness Harness)> _created = [];

    [Fact]
    public async Task Each_update_maps_onto_a_row_with_its_project_health_body_author_and_time()
    {
        var rows = await Fetch("SPL");

        var update = Assert.Single(rows, r => r.Id == Id("000000000032"));
        Assert.Equal(
            (Id("000000000010"), "atRisk", Id("000000000901"), new DateTimeOffset(2026, 8, 14, 16, 0, 0, TimeSpan.Zero)),
            (update.ProjectId, update.Health, update.AuthorId, update.CreatedAt));
        Assert.StartsWith("Keyboard resize shipped (SPL-105).", update.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_update_on_a_project_of_the_profiles_teams_comes_back()
    {
        var rows = await Fetch("SPL");

        Assert.Equal([Id("000000000031").Value, Id("000000000032").Value], rows.Select(static r => r.Id.Value).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task No_update_comes_back_for_teams_that_see_none_of_the_projects() => Assert.Empty(await Fetch("OTHER"));

    public async ValueTask DisposeAsync()
    {
        foreach (var (server, harness) in _created)
        {
            harness.Dispose();
            await server.DisposeAsync();
        }
    }

    private static ExternalId Id(string tail) => ExternalId.From(Prefix + tail);

    private async Task<IReadOnlyList<LinearProjectUpdateRow>> Fetch(string team)
    {
        var linear = await FakeLinearServer.Start();
        var harness = new LinearSourceHarness(linear.Url, linear.Token, team);
        _created.Add((linear, harness));
        var reader = new LinearProjectUpdates(harness.Sources);

        var rows = await reader.Fetch(harness.Settings, TestContext.Current.CancellationToken);

        Assert.True(rows.IsSuccess, rows.IsError ? rows.Error.Message : null);
        return rows.Value;
    }
}
