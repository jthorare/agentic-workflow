using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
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

    /// <summary>Records <paramref name="launch"/> as a started launch of the agent session <paramref name="session"/>.</summary>
    /// <param name="subject">The port returned by <see cref="Create"/>.</param>
    /// <param name="launch">The launch.</param>
    /// <param name="session">The session id.</param>
    /// <returns>Done.</returns>
    protected abstract ValueTask Converse(IGraphLaunchRuns subject, LaunchId launch, string session);

    /// <summary>Two launches of one session are one conversation, another session is another, and an unrecorded launch has none.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Launches_of_one_session_are_one_conversation()
    {
        var subject = await Create();
        await Converse(subject, A.FirstLaunchId, "s1");
        await Converse(subject, _otherLaunch, "s1");
        var third = LaunchId.From("LCH-00000000000000000000000000000003");

        var first = (await subject.ConversationOf(A.FirstLaunchId, Token)).Value;
        var resumed = (await subject.ConversationOf(_otherLaunch, Token)).Value;
        var none = (await subject.ConversationOf(third, Token)).Value;
        await Converse(subject, third, "s2");
        var another = (await subject.ConversationOf(third, Token)).Value;

        Expect.True(first is not null && first == resumed);
        Expect.True(none is null);
        Expect.True(another is not null && another != first);
    }

    /// <summary>Records <paramref name="launch"/> as asked for as the own agent of <paramref name="card"/>.</summary>
    /// <param name="subject">The port returned by <see cref="Create"/>.</param>
    /// <param name="launch">The launch.</param>
    /// <param name="card">The card, or null for a launch of no card.</param>
    /// <returns>Done.</returns>
    protected abstract ValueTask Tie(IGraphLaunchRuns subject, LaunchId launch, BoardCardId? card);

    /// <summary>A card's own launch names its card; a launch of no card and an unknown one name none.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_launch_names_the_card_it_is_the_agent_of()
    {
        var subject = await Create();
        var card = BoardCardId.From("brd-card-1");
        await Tie(subject, A.FirstLaunchId, card);
        await Tie(subject, _otherLaunch, card: null);

        var own = (await subject.CardOf(A.FirstLaunchId, Token)).Value;
        var none = (await subject.CardOf(_otherLaunch, Token)).Value;
        var unknown = (await subject.CardOf(LaunchId.From("LCH-00000000000000000000000000000003"), Token)).Value;

        Expect.Equal((BoardCardId?)card, own);
        Expect.True(none is null && unknown is null);
        Expect.Equal((BoardCardId?)card, (await subject.StampedCardOf(A.FirstLaunchId, Token)).Value);
        Expect.True((await subject.StampedCardOf(_otherLaunch, Token)).Value is null);
    }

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
