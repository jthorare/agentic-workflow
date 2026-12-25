using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>Why the Linear list is empty (#5259): "none assigned" is said only once Linear is synced.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearEmptyReasonTests
{
    private const string NotSynced = "No assigned issues synced so far";

    private readonly LinearFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("failing", "2025-12-31T22:05:00.0000000Z")]
    [InlineData("failing", null)]
    [InlineData("rereading", "2025-12-31T23:58:00.0000000Z")]
    [InlineData("ok", null)]
    public async Task Before_Linear_is_synced_an_empty_list_does_not_say_that_nothing_is_assigned(string state, string? lastSyncedAt)
    {
        _f.Mine = Empty("mine", state, lastSyncedAt);
        _f.Teams = Empty("teams", state, lastSyncedAt);

        var work = await _f.Shown(Token);

        Assert.Equal((NotSynced, true), (work.Mine.Empty, work.Mine.IsVisible));
    }

    private static RouteAnswer Empty(string group, string state, string? lastSyncedAt)
    {
        var answer = LinearFixture.Golden("filtered-empty");
        answer["group"] = group;
        answer["feed"] = new JsonObject { ["state"] = state, ["lastSyncedAt"] = lastSyncedAt, ["code"] = null, ["reread"] = null };
        return LinearFixture.Served(answer);
    }
}
