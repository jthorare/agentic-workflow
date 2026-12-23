using System.Globalization;
using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Tests.ApiGoldens.WrapSessionScenarios;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>Several 'worktree create' calls at once, each slow in git (issue 5975): git runs outside the command gate, so heartbeats go on and no create is refused as busy.</summary>
[Lane(TestLane.Integration)]
public sealed class LostSessionRegressionCreateTests
{
    [Fact(Timeout = 60_000)]
    public async Task Concurrent_worktree_creates_do_not_stop_heartbeats()
    {
        var ct = TestContext.Current.CancellationToken;
        var slow = new SlowInspector();
        await using var host = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, extra: services => services.AddSingleton<IWorktreeInspector>(slow));
        var launch = await StartLaunch(host, ct);
        var clock = Assert.IsType<FakeTimeProvider>(host.App.Services.GetRequiredService<TimeProvider>());
        var liveness = host.App.Services.GetRequiredService<LaunchLiveness>();
        liveness.Beat(launch, host.Now());
        var creates = Enumerable.Range(0, 4)
            .Select(i => host.Http.Ask(Post("/sindri/worktrees", $$"""{"branch":"fix/{{i.ToString(CultureInfo.InvariantCulture)}}","repo":"demo"}""", Human(host.Token.Value))))
            .ToArray();
        try
        {
            await slow.Entered.WaitAsync(ct);
            await BeatThroughSlowCreate(host, launch);
            await NoCreateIsRefused(clock, creates, ct);
        }
        finally
        {
            slow.Release();
        }

        Assert.All(await Task.WhenAll(creates), static answer => Assert.DoesNotContain("SND-API-009", answer.Body, StringComparison.Ordinal));
    }

    // 150 s of beats while the creates wait for git: past the 120 s that would end a silent session.
    private static async Task BeatThroughSlowCreate(GoldenHost host, LaunchId launch)
    {
        var clock = Assert.IsType<FakeTimeProvider>(host.App.Services.GetRequiredService<TimeProvider>());
        var liveness = host.App.Services.GetRequiredService<LaunchLiveness>();
        for (var beat = 0; beat < 5; beat++)
        {
            clock.Advance(TimeSpan.FromSeconds(30));
            var answer = await host.Http.Ask(Post(Route(launch, "heartbeat"), "{}", Wrap(Proof)));
            Assert.Equal(HttpStatusCode.OK, answer.Status);
            Assert.Equal(host.Now(), liveness.LastBeat(launch));
        }

        var hit = await host.Http.Ask(Post($"/sindri/launches/{launch.Value}/limit-hit", """{"kind":"pids","peak":2048}""", Wrap(Proof)));
        Assert.Equal(HttpStatusCode.OK, hit.Status);
    }

    // Three waits of 6 s, each longer than the gate's 5 s limit: a create that queued at the gate would be answered SND-API-009 by now.
    private static async Task NoCreateIsRefused(FakeTimeProvider clock, Task<Answer>[] creates, CancellationToken cancellationToken)
    {
        for (var wait = 0; wait < 3; wait++)
        {
            clock.Advance(TimeSpan.FromSeconds(6));
            await Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, cancellationToken);
        }

        Assert.DoesNotContain(creates, static c => c.IsCompleted);
    }

    private sealed class SlowInspector : IWorktreeInspector
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Entered => _entered.Task;

        public void Release() => _released.TrySetResult();

        public async ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken)
        {
            _ = _entered.TrySetResult();
            await _released.Task.WaitAsync(cancellationToken);
            return false;
        }

        public bool IsContained(string root, string path) => false;

        public bool FolderExists(string path) => false;

        public ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
