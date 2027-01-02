using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>What 'sindri board wall &lt;board&gt; --restore' sends and prints (issue 5537): one POST to the restore route, a line per block, exit 1 when a block stayed in the wall.</summary>
public sealed class CliBoardWallRestoreVerbTests : IDisposable
{
    private const string Route = "/sindri/boards/brd_1/wall/restore";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Out => _out.ToString().ReplaceLineEndings("\n");

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(args, Token);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Restore_posts_to_the_restore_route_and_prints_each_block_back()
    {
        var api = new RoutedApi().OnPostRaw(Route, HttpStatusCode.OK, """{"board":"brd_1","restored":["block:a"],"failed":[]}""");

        var code = await Run(api, "wall", "brd_1", "--restore");

        Assert.Equal((0, "restored 1 block(s) of brd_1 to their original sessions\n  back: block:a\n"), (code, Out));
        Assert.Equal(("POST", Route), (api.Calls[^1].Method, api.Calls[^1].Path));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_block_that_stayed_in_the_wall_is_printed_and_exits_1()
    {
        var api = new RoutedApi().OnPostRaw(Route, HttpStatusCode.OK, """{"board":"brd_1","restored":[],"failed":["block:b: the block is gone"]}""");

        var code = await Run(api, "wall", "brd_1", "--restore");

        Assert.Equal((1, "restored 0 block(s) of brd_1 to their original sessions\n  could not restore block:b: the block is gone\n"), (code, Out));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("--restore", "--rebuild")]
    [InlineData("--rebuild", "--restore")]
    [InlineData("--restore", "--restore")]
    public async Task Restore_with_rebuild_or_twice_is_refused_before_any_call(string first, string second)
    {
        var api = new RoutedApi();

        var code = await Run(api, "wall", "brd_1", first, second);

        Assert.NotEqual(0, code);
        Assert.Empty(api.Calls);
    }
}
