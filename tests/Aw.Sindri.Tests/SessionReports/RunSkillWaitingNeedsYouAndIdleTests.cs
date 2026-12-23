using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Skills;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>
/// A 'run_skill' session that waits on its owner (#4915): it sits idle at its prompt by design, so the idle sweep leaves it alone past 120 s while the marker is set (the node's bounded timeout ends it),
/// and the watch's answer carries the outcome, the outputs by key (redacted) or the block-author bug.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RunSkillWaitingNeedsYouAndIdleTests
{
    private readonly SessionHarness _s = new();
    private readonly FakeHostedSessions _hosted = new();
    private readonly FakeSessionNudges _nudges = new();
    private readonly InMemorySessionSnapshot _snapshot = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IdleSessions Sweeper() => new(_s.Liveness, _s.Events(), _s.Views.Slice.Clock, _hosted, _nudges, new IdleReads(_s.Files, _snapshot), new IdleHolds(new StepTakeovers(new LaunchViews(_s.Views.Views), new NoInstances(), _s.Files)));

    [Fact]
    public async Task A_skill_session_waiting_on_its_owner_is_not_ended_as_idle_past_120s()
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        _s.Files.MarkOwnerWaiting(A.FirstLaunchId, waiting: true);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(600));
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);

        Expect.Equal(0, await Sweeper().Sweep(Token));
        Expect.Equal(0, _s.Views.Slice.Store.Events.Count);

        _s.Files.MarkOwnerWaiting(A.FirstLaunchId, waiting: false);   // a later turn ended without a question: the sweep may end it again
        Expect.Equal(1, await Sweeper().Sweep(Token));
    }

    [Fact]
    public void A_finished_result_hands_on_its_outcome_and_its_outputs_by_key_redacted()
    {
        var secret = "ghp_" + new string('A', 36);
        var facts = new Dictionary<string, string>(StringComparer.Ordinal) { [SkillDescriptors.FactKeyOf("review", "findings").Value] = "/r/review.md " + secret };
        var decision = new SkillResultDecision(SkillResultKind.Complete, Reason: null, "pass", facts, Text: null, Error: null, Detail: null);

        var ended = SkillNodeWatching.Ended(AgentSessionState.Live, decision, SkillFixtures.Review);

        Assert.Equal("pass", ended.Outcome);
        Assert.Null(ended.Failure);
        Assert.Contains("/r/review.md", ended.Outputs, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, ended.Outputs, StringComparison.Ordinal);
    }

    [Fact]
    public void A_block_author_bug_ends_with_its_code_and_no_outputs()
    {
        var decision = new SkillResultDecision(SkillResultKind.StepFailed, Reason: null, Outcome: null, new Dictionary<string, string>(StringComparer.Ordinal), Text: null, SindriErrors.SkillVerdictUnmapped, "the verdict 'MAYBE' is not in the map");

        var ended = SkillNodeWatching.Ended(AgentSessionState.Live, decision, SkillFixtures.Review);

        Assert.Null(ended.Outcome);
        Assert.Null(ended.Outputs);
        Assert.StartsWith(SindriErrors.SkillVerdictUnmapped.Code + ": ", ended.Failure, StringComparison.Ordinal);
    }

    [Fact]
    public void A_session_that_ended_with_a_question_in_its_file_ends_with_neither()
    {
        var decision = new SkillResultDecision(SkillResultKind.OwnerWaiting, SkillWaitReason.Question, Outcome: null, new Dictionary<string, string>(StringComparer.Ordinal), "which base branch?", Error: null, Detail: null);

        var ended = SkillNodeWatching.Ended(new AgentSessionState(AgentSessionEnd.Exit, ExitCode: 0), decision, SkillFixtures.Review);

        Assert.Equal((null, null, null), (ended.Outcome, ended.Outputs, ended.Failure));
    }

    private sealed class NoInstances : IInstanceReader
    {
        public ValueTask<Kernel.Result<InstanceView>> Get(InstanceAddress address, CancellationToken cancellationToken) =>
            throw new NotSupportedException("a graph node's launch has no instance");
    }
}
