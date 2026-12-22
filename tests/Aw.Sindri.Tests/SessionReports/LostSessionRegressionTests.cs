using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Tests.ApiGoldens.WrapSessionScenarios;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.SessionReports;

[Lane(TestLane.Integration)]
public sealed class LostSessionRegressionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact(Timeout = 30_000)]
    public async Task A_proven_heartbeat_survives_a_busy_command_gate_while_a_silent_launch_expires()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml);
        var launch = await StartLaunch(host, ct);
        var silent = LaunchId.From("LCH-00000000000000000000000000000002");
        var gate = host.App.Services.GetRequiredService<CommandGateLock>();
        var clock = Assert.IsType<FakeTimeProvider>(host.App.Services.GetRequiredService<TimeProvider>());
        var liveness = host.App.Services.GetRequiredService<LaunchLiveness>();
        var start = host.Now();
        liveness.Beat(launch, start);
        liveness.Beat(silent, start);
        clock.Advance(TimeSpan.FromSeconds(29));
        Assert.True(await gate.Enter(clock, ct));
        try
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            var beat = host.Http.Ask(Post(Route(launch, "heartbeat"), "{}", Wrap(Proof)));
            // Drive the gate's five-second deadline even if the loopback request reaches it after the first tick.
            while (!beat.IsCompleted)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, ct);
                clock.Advance(CommandGateLock.Limit);
            }

            Assert.Equal(HttpStatusCode.OK, (await beat).Status);
            Assert.Equal(silent, Assert.Single(liveness.Silent(start.AddSeconds(126), LaunchRules.LostAfter)));
        }
        finally
        {
            gate.Exit();
        }
    }

    [Fact]
    public async Task A_lost_session_preserves_its_current_question_and_scrubs_the_secret()
    {
        var secret = "ghp_" + new string('A', 36);
        var ended = await Lost($$"""{"skill":"review","waiting":"Which branch? {{secret}}"}""");

        Assert.Null(ended.Outcome);
        Assert.Null(ended.Outputs);
        Assert.Contains("Which branch?", ended.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(secret, ended.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_result_does_not_complete_the_skill()
    {
        var ended = await Lost(json: null);

        Assert.Null(ended.Outcome);
        Assert.Null(ended.Outputs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_a_result_newer_than_the_last_prompt_can_complete_the_skill(bool stale)
    {
        var ended = await Lost("""{"skill":"review","verdict":"NEEDS_CHANGES"}""", stale);

        Assert.Equal(stale ? null : "needsChanges", ended.Outcome);
    }

    private static async Task<SkillNodeEnded> Lost(string? json, bool stale = false)
    {
        var directory = Directory.CreateTempSubdirectory("aw-lost-skill-");
        try
        {
            var s = new SessionHarness();
            var launch = A.FirstLaunchId;
            await s.Started(run: "pr-review@1:1", node: "skill");
            var sessions = new FakeAgentSessions();
            sessions.End(launch, SessionEndReason.Lost);
            var slice = s.Views.Slice;
            var recorder = new AgentLaunchRecorder(slice.Store, slice.Held, slice.Events, s.Liveness, slice.Clock);
            var watching = new SkillNodeWatching(sessions, s.Files, recorder, new AgentRuntimeOptions(PollInterval: TimeSpan.FromMilliseconds(10)), slice.Clock);
            var watch = new SkillWatch(launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, directory.FullName, s.Now.AddMinutes(-10));
            if (json is not null)
            {
                var path = SkillLaunchEnv.ResultFileOf(directory.FullName, launch);
                _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, json, Token);
                File.SetLastWriteTimeUtc(path, s.Now.AddMinutes(-5).UtcDateTime);
                s.Files.Prompt(launch, s.Now.AddMinutes(stale ? -4 : -6));
            }

            return await watching.Watch(watch, static () => { }, Token);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
