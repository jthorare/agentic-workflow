using Aw.Sindri.Core.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>The fake graph-launch-runs port honours the same contract as the ledger adapter.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeGraphLaunchRunsContractTests : GraphLaunchRunsContract
{
    protected override ValueTask<IGraphLaunchRuns> Create() => ValueTask.FromResult<IGraphLaunchRuns>(new FakeGraphLaunchRuns());

    protected override ValueTask Record(IGraphLaunchRuns subject, LaunchId launch, WorkflowRunId? run)
    {
        ((FakeGraphLaunchRuns)subject).Record(launch, run);
        return ValueTask.CompletedTask;
    }

    protected override ValueTask Tie(IGraphLaunchRuns subject, LaunchId launch, BoardCardId? card)
    {
        if (card is { } own)
        {
            ((FakeGraphLaunchRuns)subject).Tie(launch, own);
        }

        return ValueTask.CompletedTask;
    }

    protected override ValueTask Converse(IGraphLaunchRuns subject, LaunchId launch, string session)
    {
        ((FakeGraphLaunchRuns)subject).Converse(launch, session);
        return ValueTask.CompletedTask;
    }
}
