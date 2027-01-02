using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>The caller's half of 'sindri restart' against an old process that does not end (issue 7156), over a canned stop answer on the fake clock.</summary>
public sealed class RestartCommandTests : IDisposable
{
    private const int OldPid = 42;
    private const int NewPid = 43;
    private readonly SteppedClock _clock = new(new FakeTimeProvider(KnownInstants.Epoch));
    private readonly FakeControlPlaneLauncher _launcher = new();
    private readonly FakeProcessProbe _processes = new();
    private readonly StringWriter _stdout = new();
    private readonly StringWriter _stderr = new();

    public void Dispose()
    {
        _stdout.Dispose();
        _stderr.Dispose();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_old_process_that_closed_its_port_and_does_not_end_is_named_and_the_new_one_starts()
    {
        var code = await Restart(oldKeepsItsPort: false);

        Assert.Equal(0, code);
        Assert.Equal(1, _launcher.Launches);
        Assert.Contains($"pid {NewPid} serves", _stdout.ToString(), StringComparison.Ordinal);
        Assert.Contains($"pid {OldPid} is still running", _stdout.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_old_process_that_still_answers_its_port_is_never_joined_by_a_second_one()
    {
        var code = await Restart(oldKeepsItsPort: true);

        Assert.Equal(1, code);
        Assert.Equal(0, _launcher.Launches);
        Assert.Contains("SND-SETUP-012", _stderr.ToString(), StringComparison.Ordinal);
    }

    private async Task<int> Restart(bool oldKeepsItsPort)
    {
        _processes.Start(FakeProcessProbe.Holder(OldPid));
        var probe = new RestartProbe(_launcher, oldKeepsItsPort);
        using var api = new CliStubApi(HttpStatusCode.Accepted, $$"""{"pid":{{OldPid}},"epoch":3,"sequence":7}""");
        using var client = new ControlPlaneClient(probe, SliceHarness.Json, handler: api);
        var output = new Output(_stdout, _stderr, SliceHarness.Json);
        var start = new StartCommand(probe, _launcher, client, output, _clock);
        var run = new RestartCommand(client, probe, pid => _processes.Facts(pid).Running, start, output, _clock).Run([], TestContext.Current.CancellationToken);
        while (!run.IsCompleted)
        {
            await _clock.Armed(() => run.IsCompleted);
            if (!run.IsCompleted)
            {
                await _clock.Step(RestartCommand.Poll, () => run.IsCompleted);
            }
        }

        return await run;
    }

    /// <summary>The old serve answers the first check (the restart request); after it only when it keeps its port; the new one once launched.</summary>
    private sealed class RestartProbe(FakeControlPlaneLauncher launcher, bool oldKeepsItsPort) : IControlPlaneProbe
    {
        private int _calls;

        public ValueTask<Result<(ControlEndpoint Endpoint, Ping Ping)>> Check(CancellationToken cancellationToken)
        {
            var first = Interlocked.Increment(ref _calls) == 1;
            var pid = launcher.Launches > 0 ? NewPid : first || oldKeepsItsPort ? OldPid : 0;
            Result<(ControlEndpoint, Ping)> answer = pid == 0
                ? SindriErrors.NotRunning.With("nothing answers")
                : (new ControlEndpoint(new Uri("http://127.0.0.1:7410"), pid, 3), new Ping(pid, 3));
            return ValueTask.FromResult(answer);
        }
    }
}
