using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Jobs;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>The owner's proof and merge verbs, 'board outcomes', and the proof settings: what they send and how they end.</summary>
[Lane(TestLane.Unit)]
public sealed class CliCardProofRunVerbsTests : IDisposable
{
    private const string Card = "crd-a";
    private static readonly string _head = new('a', 40);
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    [Theory]
    [InlineData("merge", Card)]
    [InlineData("merge", Card, "--head", "main")]
    [InlineData("proof-run", Card)]
    [InlineData("proof-ingest", Card)]
    public async Task A_verb_without_a_whole_commit_or_a_pack_sends_nothing(params string[] args)
    {
        var api = new RoutedApi();

        Assert.Equal(2, await Run(api, ["card", .. args]));
        Assert.Empty(api.Calls);
    }

    [Fact]
    public async Task A_merge_of_another_head_than_the_live_one_is_refused_before_it_is_asked_for()
    {
        var api = new RoutedApi().OnRaw($"/sindri/board-cards/{Card}/merge", HttpStatusCode.OK, Json(new GetCardMergeResponse("acme/api#1", new string('b', 40), "reviewed", Blocker: null, "Passing") { Base = "main" }));

        Assert.Equal(1, await Run(api, "card", "merge", Card, "--head", _head));
        _ = Assert.Single(api.Calls);
    }

    [Theory]
    [InlineData(BoardProofStatus.Proven, 0)]
    [InlineData(BoardProofStatus.Stale, 1)]
    [InlineData(BoardProofStatus.Exempt, 0)]
    public async Task Outcomes_end_with_0_only_when_every_card_is_proven(BoardProofStatus status, int exit)
    {
        var read = new GetBoardOutcomesResponse(new AsOf(1, 1, ProjectedAt: null, Rebuilding: false, Stalled: false), BoardId.From("brd-a"), ClosePolicy: null, AutoMergeProven: false,
            status == BoardProofStatus.Proven ? 1 : 0, 0, status == BoardProofStatus.Stale ? 1 : 0, 0, [new BoardCardOutcome(BoardCardId.From(Card), "Checkout", "Done", Finished: true, status)])
        {
            ExemptCount = status == BoardProofStatus.Exempt ? 1 : 0,
        };
        var api = new RoutedApi().OnRaw("/sindri/boards/brd-a/outcomes", HttpStatusCode.OK, Json(read));

        Assert.Equal(exit, await Run(api, "outcomes", "brd-a", "--no-fence"));
        Assert.Contains("crd-a  Checkout", _out.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_proof_command_takes_every_word_after_it_and_the_two_close_rules_go_together()
    {
        var api = new RoutedApi().OnPostRaw("/sindri/boards/brd-a/settings", HttpStatusCode.BadRequest, "{}");

        _ = await Run(api, "settings", "brd-a", "--auto-merge-proven", "on", "--proof-runner-mode", "ui-evidence", "--proof-runner-cmd", "bash", "prove.sh", "--json");
        var half = await Run(new RoutedApi(), "settings", "brd-a", "--require-sweeps", "on");

        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        var runner = sent.RootElement.GetProperty("proofRunner");
        Assert.Equal(["bash", "prove.sh", "--json"], runner.GetProperty("command").EnumerateArray().Select(static a => a.GetString()!), StringComparer.Ordinal);
        Assert.Equal(("uiEvidencePack", 300, true), (runner.GetProperty("mode").GetString(), runner.GetProperty("timeoutSeconds").GetInt32(), sent.RootElement.GetProperty("autoMergeProven").GetBoolean()));
        Assert.Equal(2, half);
    }

    [Theory]
    [InlineData(JobState.Succeeded, null, 0, "proven: why")]
    [InlineData(JobState.Failed, "SND-PROOF-009", 1, "not proven: why")]
    [InlineData(JobState.Failed, "SND-PROOF-010", 2, "tool error: why")]
    [InlineData(JobState.Failed, "SND-PROOF-011", 2, "tool error: why")]
    public async Task A_script_can_tell_a_failed_proof_from_a_broken_command(JobState state, string? code, int exit, string says)
    {
        var api = new RoutedApi().OnPostRaw("/sindri/board-cards/proof-run", HttpStatusCode.Accepted, JobRig.Body(JobRig.Started))
            .OnRaw("/sindri/jobs/" + JobRig.Id, HttpStatusCode.OK, JobRig.View(state, 0, "why", code));

        Assert.Equal(exit, await Run(api, "card", "proof-run", Card, "--head", _head));
        Assert.StartsWith(says, _out.ToString(), StringComparison.Ordinal);
    }

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(args, Token);
    }

    private static string Json<T>(T value) => Encoding.UTF8.GetString(AwJson.Serialize(value, SliceHarness.Json));
}
