using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Mate;

public sealed class MateWatchVerbTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task A_watch_rides_out_a_restart_of_Sindri()
    {
        using var api = new Restarting(failures: 2);
        var found = (new ControlEndpoint(new Uri("http://127.0.0.1:1/"), 1, 1), new Ping(1, 1));
        using var client = new ControlPlaneClient(new FakeControlPlaneProbe { Answer = found }, SliceHarness.Json, handler: api);
        await using var stdout = new StringWriter();
        await using var stderr = new StringWriter();

        var exit = await new MateWatchVerb(client, new Output(stdout, stderr, SliceHarness.Json), static (_, _) => Task.FromResult<Kernel.Error?>(null), patience: TimeSpan.FromMinutes(1), pause: TimeSpan.FromMilliseconds(1))
            .Run(["--until-event", "--after", "7", "--json"], Token);

        Assert.Equal(0, exit);
        Assert.Equal(3, api.Asked.Count);
        Assert.All(api.Asked, static query => Assert.Equal("?after=7", query));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_watch_gives_up_when_Sindri_stays_down()
    {
        using var client = new ControlPlaneClient(new FakeControlPlaneProbe(), SliceHarness.Json);
        await using var stdout = new StringWriter();
        await using var stderr = new StringWriter();
        var tries = 0;

        var exit = await new MateWatchVerb(client, new Output(stdout, stderr, SliceHarness.Json),
            (_, _) => Task.FromResult<Kernel.Error?>(++tries > 0 ? SindriErrors.NotRunning.With("down") : null), patience: TimeSpan.FromMilliseconds(50), pause: TimeSpan.FromMilliseconds(1))
            .Run(["--until-event"], Token);

        Assert.Equal(4, exit);
        Assert.True(tries > 1);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task For_is_one_limit_across_the_retries()
    {
        using var api = new Restarting(failures: int.MaxValue);
        var found = (new ControlEndpoint(new Uri("http://127.0.0.1:1/"), 1, 1), new Ping(1, 1));
        using var client = new ControlPlaneClient(new FakeControlPlaneProbe { Answer = found }, SliceHarness.Json, handler: api);
        await using var stdout = new StringWriter();
        await using var stderr = new StringWriter();

        var exit = await new MateWatchVerb(client, new Output(stdout, stderr, SliceHarness.Json), static (_, _) => Task.FromResult<Kernel.Error?>(null), patience: TimeSpan.FromMinutes(5), pause: TimeSpan.FromMilliseconds(100))
            .Run(["--until-event", "--for", "2s"], Token);

        Assert.Equal(1, exit);
        Assert.Equal("?for=2", api.Asked[0]);
        Assert.Equal("?for=1", api.Asked[^1]);
        Assert.Contains("unreachable", stderr.ToString(), StringComparison.Ordinal);
    }

    // refuses the first calls as a stopped server does, then answers a batch
    private sealed class Restarting(int failures) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.Query);
            return Asked.Count <= failures
                ? throw new HttpRequestException("connection refused")
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"events":[]}""", Encoding.UTF8, "application/json") });
        }
    }
}
