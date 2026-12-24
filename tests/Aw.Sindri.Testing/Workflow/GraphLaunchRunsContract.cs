using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Xunit;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>
/// The contract every <see cref="IGraphLaunchRuns"/> honours (boards spec REQ-9): a launch recorded with a graph run returns that run,
/// a launch recorded with no graph run returns null, and an unrecorded launch fails closed with SND-LAUNCH-404.
/// </summary>
public abstract class GraphLaunchRunsContract
{
    private static readonly LaunchId _otherLaunch = LaunchId.From("LCH-00000000000000000000000000000002");
    private static readonly WorkflowRunId _run = WorkflowRunId.From("nightly@3:12");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A fresh port over no recorded launches.</summary>
    /// <returns>The port.</returns>
    protected abstract ValueTask<IGraphLaunchRuns> Create();

    /// <summary>Records <paramref name="launch"/> as started by <paramref name="run"/>, or by no graph run when <paramref name="run"/> is null.</summary>
    /// <param name="subject">The port returned by <see cref="Create"/>.</param>
    /// <param name="launch">The launch.</param>
    /// <param name="run">The graph run that launched it, or null for a non-graph launch.</param>
    /// <returns>Done.</returns>
    protected abstract ValueTask Record(IGraphLaunchRuns subject, LaunchId launch, WorkflowRunId? run);

    /// <summary>A launch recorded with a graph run returns that run.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_recorded_graph_launch_returns_its_run()
    {
        var subject = await Create();
        await Record(subject, A.FirstLaunchId, _run);

        var answer = await subject.RunOf(A.FirstLaunchId, Token);

        Expect.True(answer.IsSuccess);
        Expect.Equal((WorkflowRunId?)_run, answer.Value);
    }

    /// <summary>A launch recorded with no graph run returns null.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_recorded_non_graph_launch_returns_null()
    {
        var subject = await Create();
        await Record(subject, A.FirstLaunchId, run: null);

        var answer = await subject.RunOf(A.FirstLaunchId, Token);

        Expect.True(answer.IsSuccess);
        Expect.True(answer.Value is null);
    }

    /// <summary>An unrecorded launch fails closed with SND-LAUNCH-404 instead of returning null.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_unrecorded_launch_returns_snd_launch_404()
    {
        var subject = await Create();

        var answer = await subject.RunOf(A.FirstLaunchId, Token);

        Expect.True(answer.IsError);
        Expect.Equal(SindriErrors.LaunchNotFound.Code, answer.Error.Code);
    }

    /// <summary>Lookup is keyed by launch id: one recorded launch does not answer for another.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Lookup_is_keyed_by_launch_id()
    {
        var subject = await Create();
        await Record(subject, A.FirstLaunchId, _run);

        var recorded = await subject.RunOf(A.FirstLaunchId, Token);
        var missing = await subject.RunOf(_otherLaunch, Token);

        Expect.True(recorded.IsSuccess);
        Expect.Equal((WorkflowRunId?)_run, recorded.Value);
        Expect.True(missing.IsError);
        Expect.Equal(SindriErrors.LaunchNotFound.Code, missing.Error.Code);
    }
}
