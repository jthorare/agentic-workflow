using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Features.ListWorkshopRuns;
using Aw.Sindri.Testing;
using Aw.Workshop.Core;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri workshop start|status|stop' (issue 7047) over a routed API: what it asks for, what it prints and its exit codes.</summary>
[Lane(TestLane.Unit)]
public sealed class CliWorkshopRunVerbsTests : IDisposable
{
    private const string Id = "0123456789abcdef0123456789abcdef";

    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    [Fact]
    public async Task Start_waits_until_the_page_answers_and_prints_its_address()
    {
        var api = new RoutedApi().OnPost("/sindri/workshop/start", HttpStatusCode.OK, Run(WorkshopRunState.Starting)).On("/sindri/workshop/runs/" + Id, HttpStatusCode.OK, Run(WorkshopRunState.Ready));

        Assert.Equal(0, await Run(api, "start"));

        Assert.Equal("""{"repo":null,"worktree":"/work/demo"}""", api.Calls[0].Body);
        Assert.Equal($"{Id}  demo  ready  /work/demo\n  web  ready  port 4002\n  http://127.0.0.1:4002/\n", _out.ToString());
    }

    [Fact]
    public async Task Start_with_no_wait_returns_at_once()
    {
        var api = new RoutedApi().OnPost("/sindri/workshop/start", HttpStatusCode.OK, Run(WorkshopRunState.Starting));

        Assert.Equal(0, await Run(api, "start", "--no-wait"));

        _ = Assert.Single(api.Calls);
    }

    [Fact]
    public async Task Status_of_a_failed_run_shows_the_last_lines_of_the_step_and_exits_1()
    {
        var api = new RoutedApi().On("/sindri/workshop/runs/" + Id, HttpStatusCode.OK, Run(WorkshopRunState.Failed));

        Assert.Equal(1, await Run(api, "status", Id));

        Assert.Equal($"{Id}  demo  failed  /work/demo\n  web  failed  port 4002\n    no module named api\n  step 'web': it ended with 1\n", _out.ToString());
    }

    [Fact]
    public async Task Status_without_a_run_lists_them_all()
    {
        var api = new RoutedApi().On("/sindri/workshop/runs", HttpStatusCode.OK, new ListWorkshopRunsResponse([]));

        Assert.Equal(0, await Run(api, "status"));

        Assert.Equal("no app was started since Sindri started\n", _out.ToString().ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task Stop_ends_the_run_it_names()
    {
        var api = new RoutedApi().OnPost($"/sindri/workshop/runs/{Id}/stop", HttpStatusCode.OK, Run(WorkshopRunState.Stopped));

        Assert.Equal(0, await Run(api, "stop", Id));

        Assert.StartsWith($"{Id}  demo  stopped", _out.ToString(), StringComparison.Ordinal);
    }

    private static WorkshopRun Run(WorkshopRunState state)
    {
        var failed = state == WorkshopRunState.Failed;
        var step = state switch
        {
            WorkshopRunState.Ready => WorkshopStepState.Ready,
            WorkshopRunState.Failed => WorkshopStepState.Failed,
            WorkshopRunState.Starting or WorkshopRunState.Stopping or WorkshopRunState.StillRunning or WorkshopRunState.Stopped or WorkshopRunState.Crashed => WorkshopStepState.Stopped,
            _ => WorkshopStepState.Stopped,
        };
        return new WorkshopRun(WorkshopRunId.From(Id), "demo", "/work/demo", state, failed ? "step 'web': it ended with 1" : null, state == WorkshopRunState.Ready ? "http://127.0.0.1:4002/" : null, DateTimeOffset.UnixEpoch, EndedAt: null,
            [new WorkshopRunStep("web", WorkshopStepKind.Server, step, 4002, failed ? 1 : null, failed ? ["no module named api"] : [])]);
    }

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        using var typed = new StringReader(string.Empty);
        return await new WorkshopVerbs(client, new Output(_out, _error, SliceHarness.Json), "/work/demo", new KeyboardPrompt(typed, _error, Terminal: false), TimeProvider.System).Run(["workshop", .. args], TestContext.Current.CancellationToken);
    }
}
