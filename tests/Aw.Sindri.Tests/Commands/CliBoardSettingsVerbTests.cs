using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>What 'sindri board settings' sends to POST /sindri/boards/{board}/settings and prints.</summary>
[Lane(TestLane.Unit)]
public sealed class CliBoardSettingsVerbTests : IDisposable
{
    private const string Route = "/sindri/boards/brd_1/settings";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly string _limited = Encoding.UTF8.GetString(AwJson.Serialize(
        new BoardSettingsResponse(new BoardRow(BoardId.From("brd_1"), "Sprint 12", DefaultBoard.Columns, "jthorare/web", KnownInstants.Epoch, AutoMove: true) { MaxConcurrentAgents = 3 }, Sequence: 15), SliceHarness.Json));

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(args, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_limit_alone_is_sent_without_auto_move()
    {
        var api = new RoutedApi().OnPostRaw(Route, HttpStatusCode.OK, _limited);

        var code = await Run(api, "settings", "brd_1", "--max-agents", "3");

        Assert.Equal((0, "board brd_1 autoMove=on maxConcurrentAgents=3\n"), (code, _out.ToString().ReplaceLineEndings("\n")));
        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        Assert.Equal(3, sent.RootElement.GetProperty("maxConcurrentAgents").GetInt32());
        Assert.True(!sent.RootElement.TryGetProperty("autoMove", out var move) || move.ValueKind == JsonValueKind.Null);
    }

    [Theory]
    [InlineData("settings", "brd_1")]
    [InlineData("settings", "--max-agents", "3")]
    [InlineData("settings", "brd_1", "--max-agents", "-1")]
    [InlineData("settings", "brd_1", "--max-agents", "many")]
    [InlineData("settings", "brd_1", "--max-agents")]
    [InlineData("settings", "brd_1", "--auto-move", "maybe")]
    public async Task What_it_cannot_read_sends_nothing(params string[] args)
    {
        var api = new RoutedApi();

        var code = await Run(api, args);

        Assert.Equal(2, code);
        Assert.Empty(api.Calls);
        Assert.Contains("--max-agents", _error.ToString(), StringComparison.Ordinal);
    }
}
