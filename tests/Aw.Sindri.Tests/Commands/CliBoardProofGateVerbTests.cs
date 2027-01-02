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

/// <summary>What 'sindri board enable-proof-gate' sends and prints.</summary>
[Lane(TestLane.Unit)]
public sealed class CliBoardProofGateVerbTests : IDisposable
{
    private const string Route = "/sindri/boards/brd_1/proof-gate";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly string _done = Encoding.UTF8.GetString(AwJson.Serialize(
        new EnableBoardProofGateResponse(new BoardRow(BoardId.From("brd_1"), "Shop", ["Build", "Done"], "acme/shop", KnownInstants.Epoch) { AutoMergeProven = true },
            [new BoardProofWorkflow("proof-gate-1", Made: true, On: true), new BoardProofWorkflow("build-proof-1", Made: false, On: false)],
            [new BoardProofRule("Proof Gate", "proof-gate-1", Saved: true), new BoardProofRule("Ready to merge", "merge-proven-1", Saved: false)],
            ["Auto-move is off."]), SliceHarness.Json));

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
        return await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(["enable-proof-gate", .. args], TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_flags_are_sent_and_the_result_is_one_line_each()
    {
        var api = new RoutedApi().OnPostRaw(Route, HttpStatusCode.OK, _done);

        var code = await Run(api, "brd_1", "--auto-merge-proven", "--require-sweeps", "--proof-runner-mode", "ui-evidence", "--proof-runner-cmd", "bash", "prove.sh", "--json");

        Assert.Equal((0, "proof gate on brd_1 autoMergeProven=on\nworkflow proof-gate-1 made on\nworkflow build-proof-1 kept off\ncolumn Proof Gate: runs proof-gate-1\ncolumn Ready to merge: kept its rule\nAuto-move is off.\n"),
            (code, _out.ToString().ReplaceLineEndings("\n")));
        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        var root = sent.RootElement;
        Assert.Equal((true, true, false), (root.GetProperty("autoMergeProven").GetBoolean(), root.GetProperty("requireSweeps").GetBoolean(), root.GetProperty("requireLiveAppPack").GetBoolean()));
        Assert.Equal(["bash", "prove.sh", "--json"], root.GetProperty("proofRunner").GetProperty("command").EnumerateArray().Select(static w => w.GetString()!), StringComparer.Ordinal);   // why: every word of the command is a string
        Assert.Equal("uiEvidencePack", root.GetProperty("proofRunner").GetProperty("mode").GetString());
    }

    [Theory]
    [InlineData]
    [InlineData("brd_1", "brd_2")]
    [InlineData("brd_1", "--proof-runner-mode", "cli")]
    [InlineData("brd_1", "--proof-runner-cmd")]
    [InlineData("brd_1", "--auto-merge")]
    public async Task A_call_that_says_something_else_prints_the_usage_and_sends_nothing(params string[] args)
    {
        var api = new RoutedApi();

        Assert.NotEqual(0, await Run(api, args));
        Assert.Empty(api.Calls);
        Assert.Contains("enable-proof-gate <board>", _error.ToString() + _out, StringComparison.Ordinal);
    }
}
