using System.Net;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Cli.Commands;
using Aw.Sindri.Client;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>The words of 'proof-policy', 'proof-accept-baseline' and the benchmark settings, and what they send.</summary>
[Lane(TestLane.Unit)]
public sealed class CliCardProofPolicyVerbsTests : IDisposable
{
    private const string Card = "crd-a";

    private static readonly string _head = new('b', 40);

    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    [Fact]
    public async Task A_policy_goes_out_with_its_mode_commit_and_reason()
    {
        var answer = new SetCardProofPolicyResponse(BoardCardId.From(Card), new CardProofPolicy(ProofPolicyMode.Exempt, "Only docs changed", _head));
        var api = new RoutedApi().OnPostRaw("/sindri/board-cards/proof-policy", HttpStatusCode.OK, Json(answer));

        Assert.Equal(0, await Run(api, "card", "proof-policy", Card, "--mode", "exempt", "--head", _head, "--reason", "Only docs changed"));

        using var sent = JsonDocument.Parse(Assert.Single(api.Calls).Body!);
        Assert.Equal(("exempt", _head, "Only docs changed"), (Text(sent, "mode"), Text(sent, "head"), Text(sent, "reason")));
        Assert.Contains(_head, _out.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("proof-policy", Card)]
    [InlineData("proof-policy", Card, "--mode", "none")]
    [InlineData("proof-policy", Card, "--mode", "exempt", "--head", "abc")]
    [InlineData("proof-accept-baseline", Card, "--accept-all")]
    [InlineData("proof-accept-baseline", Card, "--head", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb")]
    [InlineData("proof-accept-baseline", Card, "--head", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "--accept-all", "--baseline-key", "home")]
    public async Task Words_that_name_no_policy_commit_or_screen_send_nothing(params string[] words)
    {
        var api = new RoutedApi();

        Assert.Equal(2, await Run(api, ["card", .. words]));
        Assert.Empty(api.Calls);
    }

    [Fact]
    public async Task One_screen_is_accepted_by_its_name()
    {
        var api = new RoutedApi().OnPostRaw($"/sindri/board-cards/{Card}/proof/accept-baseline", HttpStatusCode.OK, Json(new AcceptProofBaselineResponse(BoardCardId.From(Card), _head, ["home"])));

        Assert.Equal(0, await Run(api, "card", "proof-accept-baseline", Card, "--head", _head, "--baseline-key", "home"));

        using var sent = JsonDocument.Parse(Assert.Single(api.Calls).Body!);
        Assert.Equal((_head, "home", false), (Text(sent, "head"), Text(sent, "baselineKey"), sent.RootElement.GetProperty("acceptAll").GetBoolean()));
        Assert.Equal("accepted home\n", _out.ToString());
    }

    [Fact]
    public async Task One_changed_benchmark_setting_sends_the_boards_command_and_its_other_settings_back()
    {
        var kept = new ProofRunnerConfig(["bash", "bench.sh"], ProofRunnerMode.PairedBenchmark, TimeoutSeconds: 120, NeedsSubjective: true, AllowedEnvKeys: ["API_URL"])
        {
            Benchmark = new ProofBenchmarkConfig(WarmupRuns: 3),
        };
        var api = Board(kept);

        _ = await Run(api, "settings", "brd-a", "--benchmark-samples", "7", "--benchmark-noise-floor", "2.5", "--proof-default-policy", "invariant-only");

        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        var runner = AwJson.Deserialize<ProofRunnerConfig>(System.Text.Encoding.UTF8.GetBytes(sent.RootElement.GetProperty("proofRunner").GetRawText()), SliceHarness.Json).Value;
        Assert.Equal(kept.Command, runner.Command, StringComparer.Ordinal);
        Assert.Equal((ProofRunnerMode.PairedBenchmark, 120, true, ProofPolicyMode.InvariantOnly), (runner.Mode, runner.TimeoutSeconds, runner.NeedsSubjective, runner.DefaultPolicy));
        Assert.Equal(["API_URL"], runner.AllowedEnvKeys!, StringComparer.Ordinal);
        Assert.Equal(new ProofBenchmarkConfig(WarmupRuns: 3, Samples: 7, NoiseFloorPercent: 2.5), runner.Benchmark);
    }

    [Fact]
    public async Task A_setting_of_a_command_the_board_does_not_have_changes_nothing()
    {
        var api = Board(runner: null);

        Assert.NotEqual(0, await Run(api, "settings", "brd-a", "--benchmark-samples", "7"));
        Assert.DoesNotContain(api.Calls, static c => c.Method == "POST");
    }

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(args, TestContext.Current.CancellationToken);
    }

    private static RoutedApi Board(ProofRunnerConfig? runner)
    {
        var board = new BoardRow(BoardId.From("brd-a"), "Proof", ["To Do", "Done"], Repo: null, DateTimeOffset.UnixEpoch) { ProofRunner = runner };
        var read = new GetBoardsResponse(new AsOf(1, 1, ProjectedAt: null, Rebuilding: false, Stalled: false), [], new ComposedBoard(board, [], [], 0, Github: null), []);
        return new RoutedApi().OnRaw("/sindri/boards/brd-a", HttpStatusCode.OK, Json(read)).OnPostRaw("/sindri/boards/brd-a/settings", HttpStatusCode.BadRequest, "{}");
    }

    private static string? Text(JsonDocument sent, string name) => sent.RootElement.GetProperty(name).GetString();

    private static string Json<T>(T value) => System.Text.Encoding.UTF8.GetString(AwJson.Serialize(value, SliceHarness.Json));
}
