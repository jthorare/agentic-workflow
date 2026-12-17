using Aw.Context.Testing.Linear;

namespace Aw.Context.Tests.Linear;

/// <summary>One synced world for the issue filter's tests: the oldest issue is the only match, under more newer issues than the largest page holds.</summary>
public sealed class LinearIssueFilterFixture : IAsyncLifetime
{
    /// <summary>How many newer issues match none of the filters: more than a page of 200 holds.</summary>
    public const int Newer = 205;

    internal LinearHubWorld World { get; private set; } = null!;   // why: xUnit awaits InitializeAsync before any test sees the fixture

    public async ValueTask InitializeAsync()
    {
        World = await LinearHubWorld.Start(static seed =>
        {
            _ = seed.Team("ENG").Label("bug").Label("chore")
                .Project("Launch").Project("Other")
                .Initiative("Growth").Initiative("Checkout", ["Launch"], "Growth").Initiative("Elsewhere", ["Other"])
                .Issue("ENG", "The oldest issue", new FakeLinearIssueSeed { State = "In Progress", Priority = 1, Project = "Launch", Labels = ["chore", "bug"] });
            for (var n = 0; n < Newer; n++)
            {
                _ = seed.Issue("ENG", "A newer issue", new FakeLinearIssueSeed { State = "Todo", Priority = 3, Project = "Other", Labels = ["chore"] });
            }
        });
        _ = await World.Tick();
    }

    public ValueTask DisposeAsync() => World.DisposeAsync();
}
