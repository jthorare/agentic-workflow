using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Features.GetWorkshop;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri workshop show|approve' (issue 7047) over a routed API: the checkout it asks for, what it prints and bad usage.</summary>
[Lane(TestLane.Unit)]
public sealed class CliWorkshopVerbsTests : IDisposable
{
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly WorkshopApproval _approval = new("demo", "abc", DateTimeOffset.UnixEpoch, "human:cli");
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    [Fact]
    public async Task Show_reads_the_current_folder_and_prints_every_part_a_person_approves()
    {
        var api = new RoutedApi().On("/sindri/workshop", HttpStatusCode.OK, new GetWorkshopResponse("demo", "/work/demo", "abc", Approved: false, Approval: null,
        [
            new WorkshopStep("install", WorkshopStepKind.Command, ["npm", "ci"], Dir: "web"),
            new WorkshopStep("api", WorkshopStepKind.Server, ["serve", "a b", "{port}"], Ready: "/health", Settings: ".env", Open: true),
        ]));

        Assert.Equal(0, await Run(api, "show"));

#pragma warning disable MA0136 // a raw string with line ends is the readable form of this output
        Assert.Equal("""
            demo  /work/demo
              1. install  command  npm ci  in web
              2. api  server  serve 'a b' {port}  settings .env  ready at /health  opens
            not approved. A person approves exactly these steps with: sindri workshop approve abc

            """.ReplaceLineEndings("\n"), _out.ToString().ReplaceLineEndings("\n"));
#pragma warning restore MA0136
        Assert.EndsWith("worktree=%2Fwork%2Fdemo%2Fsrc", api.Calls[^1].Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Approve_sends_the_hash_with_the_checkout()
    {
        var api = new RoutedApi().OnPost("/sindri/workshop/approve", HttpStatusCode.OK, _approval);

        Assert.Equal(0, await Run(api, "approve", "abc", "--worktree", "../other"));

        Assert.Equal("approved for demo\n", _out.ToString().ReplaceLineEndings("\n"));
        Assert.Equal("""{"hash":"abc","repo":null,"worktree":"/work/demo/other"}""", api.Calls[^1].Body);
    }

    [Theory]
    [InlineData("show", "extra")]
    [InlineData("approve")]
    [InlineData("approve", "abc", "--repo")]
    [InlineData("other")]
    [InlineData]
    public async Task Bad_usage_calls_nothing(params string[] args)
    {
        var api = new RoutedApi();

        Assert.Equal(2, await Run(api, args));
        Assert.Empty(api.Calls);
        Assert.Contains("usage: sindri workshop", _error.ToString(), StringComparison.Ordinal);
    }

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new WorkshopVerbs(client, new Output(_out, _error, SliceHarness.Json), "/work/demo/src").Run(["workshop", .. args], TestContext.Current.CancellationToken);
    }
}
