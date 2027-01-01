using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.ApiGoldens.WrapSessionScenarios;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>A session Sindri's own stop ends reads as interrupted, stays ended across restarts, and keeps its question and branch.</summary>
[Lane(TestLane.Integration)]
public sealed class RestartRecoveryTests
{
    [Fact(Timeout = 60_000)]
    public async Task A_stop_records_interrupted_and_two_restarts_neither_revive_the_session_nor_call_it_lost()
    {
        var ct = TestContext.Current.CancellationToken;
        using var home = new TempHome();
        LaunchId launch;
        await using (var first = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, home: home.Path))
        {
            launch = await StartLaunch(first, ct);
            await ViewScenarios.CatchUp(first, ct);
            first.App.Services.GetRequiredService<LaunchLiveness>().Interrupting(launch, interrupting: true);
            await using var scope = first.App.Services.CreateAsyncScope();
            var events = scope.ServiceProvider.GetRequiredService<LaunchSessionEvents>();
            Assert.True((await events.End(launch, SessionEndReason.Exit, exitCode: 129, ct)).IsSuccess);   // the wrapper's or the launcher's report of the kill
            await JobHost.ReleaseLease(first, ct);
        }

        for (var restart = 1U; restart <= 2; restart++)
        {
            await using var host = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, home: home.Path, idScope: restart);
            await ViewScenarios.CatchUp(host, ct);
            await using (var scope = host.App.Services.CreateAsyncScope())
            {
                Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<ILostSessions>().Sweep(ct));
                var row = (await scope.ServiceProvider.GetRequiredService<ILaunchViews>().Get(launch, ct)).Value;
                Assert.NotNull(row);
                Assert.False(row.Live);
                Assert.Equal((SessionEndReason.Interrupted, null), (row.Ended!.Reason, row.Ended.ExitCode));
            }

            var late = await host.Http.Ask(Post(Route(launch, "heartbeat"), "{}", Wrap(Proof)));
            Assert.NotEqual(HttpStatusCode.OK, late.Status);
            await JobHost.ReleaseLease(host, ct);
        }
    }

    [Fact]
    public async Task An_exit_outside_a_stop_is_still_an_exit()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new SessionHarness();
        await harness.Started();
        harness.Liveness.Interrupting(A.FirstLaunchId, interrupting: true);
        harness.Liveness.Interrupting(A.FirstLaunchId, interrupting: false);   // the host couldn't stop it

        Assert.True((await harness.Events().End(A.FirstLaunchId, SessionEndReason.Exit, exitCode: 0, ct)).IsSuccess);

        var recorded = Assert.Single(harness.Views.Slice.Store.Events);
        Assert.Equal(SessionEndReason.Exit, harness.Views.Slice.Events.Payload<SessionEnded>(recorded).Value.Reason);
    }

    [Fact]
    public async Task An_interrupted_session_fails_the_step_with_its_branch_and_question_and_takes_no_edge()
    {
        var reference = new AgentNodeRef(WorkflowRunId.From("triage@1:1"), NodeId.From("bugfix"), ItemIndex: 0);
        var watch = Watch("""{"skill":"bugFixOrchestrator","status":"resolved","waiting":"Which base branch?"}""");

        var (ending, outcome) = await GraphAgentLoop.SkillEnded(watch, reference);

        Assert.Null(outcome);
        Assert.StartsWith("interrupted: Sindri stopped", ending.Failure, StringComparison.Ordinal);
        Assert.Contains("wf/triage/1-1-bugfix/work", ending.Failure, StringComparison.Ordinal);
        Assert.Contains("Answer the saved question: Which base branch?", ending.Failure, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_result_finished_before_the_stop_still_completes_the_step()
    {
        var reference = new AgentNodeRef(WorkflowRunId.From("triage@1:1"), NodeId.From("bugfix"), ItemIndex: 0);
        var watch = Watch("""{"skill":"bugFixOrchestrator","status":"partial","branch":"fix/x"}""");

        var (ending, outcome) = await GraphAgentLoop.SkillEnded(watch, reference);

        Assert.Equal("partial", outcome);
        Assert.Null(ending.Failure);
    }

    private static Task<SkillNodeEnded> Watch(string json)
    {
        var started = DateTimeOffset.UnixEpoch;
        var file = new SkillResultFile(Encoding.UTF8.GetBytes(json), started.AddSeconds(1));
        var block = SkillFixtures.BugFixOrchestrator;
        var decision = SkillResultReader.Decide(new SkillResultInput(file, "bugFixOrchestrator", block, started, LastHandledTurnEnd: null, static _ => true));
        return Task.FromResult(SkillNodeWatching.Ended(new AgentSessionState(AgentSessionEnd.Interrupted), decision, block));
    }
}
