using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>The client's Rex Wall restore call (issue 5537): the route it posts to and what it reads back.</summary>
[Lane(TestLane.Unit)]
public sealed class SindriApiClientRexWallTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RestoreRexWall_posts_to_the_boards_restore_route_and_reads_both_lists()
    {
        using var handler = new Canned("""{"board":"brd_1","restored":["block:a"],"failed":["block:b: the block is gone"]}""");
        using var http = new HttpClient(handler);

        var read = await new SindriApiClient(http, new InMemoryHumanToken("tok-1"), TimeProvider.System).RestoreRexWall(_api, "brd_1", Token);

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : string.Empty);
        Assert.Equal(["block:a"], read.Value.Restored ?? []);
        Assert.Equal(["block:b: the block is gone"], read.Value.Failed ?? []);
        var (method, path) = Assert.Single(handler.Seen);
        Assert.Equal((HttpMethod.Post, "/sindri/boards/brd_1/wall/restore"), (method, path));
    }

    private sealed class Canned(string body) : HttpMessageHandler
    {
        internal List<(HttpMethod Method, string Path)> Seen { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen.Add((request.Method, request.RequestUri!.AbsolutePath));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
