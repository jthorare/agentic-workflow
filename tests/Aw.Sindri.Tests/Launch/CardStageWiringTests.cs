using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Host;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Stage ownership stays off in the product launcher until something delivers later turns to the stage's session.</summary>
public sealed class CardStageWiringTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task The_product_launcher_claims_no_card_stage_yet()
    {
        using var home = new TempHome();
        await using var provider = Composition.Compose(new ServiceCollection(), name => name == "AW_STATE_DIR" ? home.Path : null, new FakeTimeProvider())
            .BuildServiceProvider();
        var launcher = provider.GetRequiredService<ILauncher>();
        var node = NodeRunAddress.Of(WorkflowRunId.From("flow@1:1"), NodeId.From("build"));
        var request = A.LaunchRequest().WithLaunch(node.Launch()).InDirectory(home.Path).Build() with { Agent = AgentId.From("no-such-agent"), Node = node };

        var result = await launcher.Launch(request, TestContext.Current.CancellationToken);

        // The stage check runs first and refuses a node whose run it can't find (SND-CARD-409); without it the launch fails on the agent.
        Assert.False(string.Equals("SND-CARD-409", Assert.IsType<FailedLaunch>(result).Error.Code, StringComparison.Ordinal));
    }
}
