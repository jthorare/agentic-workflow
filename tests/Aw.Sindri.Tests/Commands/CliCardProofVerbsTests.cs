using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Commands;

/// <summary>What 'sindri board card proof-check' sends, and what 'proof' prints and exits with (issue 7049).</summary>
[Lane(TestLane.Unit)]
public sealed class CliCardProofVerbsTests : IDisposable
{
    private const string Card = "crd-a";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly TempHome _home = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
        _home.Dispose();
    }

    [Fact]
    public async Task A_check_goes_out_as_it_is_in_its_file()
    {
        var file = Path.Combine(_home.Path, "check.json");
        await File.WriteAllTextAsync(file, "{ \"steps\": [] }\n", Token);
        var api = new RoutedApi().OnPostRaw("/sindri/board-cards/proof-check", HttpStatusCode.OK, Json(new FreezeProofCheckResponse(new string('d', 64), Changed: true)));

        var code = await Run(api, "card", "proof-check", Card, "--file", file);

        Assert.Equal((0, "kept check dddddddddddd\n"), (code, _out.ToString()));
        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        Assert.Equal((Card, "{ \"steps\": [] }\n"), (sent.RootElement.GetProperty("card").GetString(), sent.RootElement.GetProperty("script").GetString()));
    }

    [Theory]
    [InlineData(ProofVerdict.Fixed, ProofAge.Current, 0, "fixed  why")]
    [InlineData(ProofVerdict.Fixed, ProofAge.CommitChanged, 1, "fixed (out of date: the card has a newer commit)  why")]
    [InlineData(ProofVerdict.ComesAndGoes, ProofAge.Current, 1, "comes and goes  why")]
    [InlineData(ProofVerdict.CantTell, ProofAge.CheckChanged, 1, "can't tell (out of date: the check was changed)  why")]
    public async Task Only_a_current_fixed_ends_with_0(ProofVerdict verdict, ProofAge age, int exit, string line)
    {
        var proof = new FixProof(BoardCardId.From(Card), new string('d', 64), new string('a', 40), new string('b', 40), KnownInstants.Epoch, verdict, "why", [new ProofRun(ProofSide.Old, 1, ProofAnswer.Failed, "step 2")], []) { Steps = ["1. Open /."], OldNamedBy = "session:cli" };
        var api = new RoutedApi().OnRaw($"/sindri/board-cards/{Card}/proof", HttpStatusCode.OK, Json(new GetFixProofResponse(proof.CheckHash, proof.Steps, proof, age, new ProofTally(3, 1, 1, 0))));

        var code = await Run(api, "card", "proof", Card);

        Assert.Equal(exit, code);
        Assert.StartsWith(line, _out.ToString(), StringComparison.Ordinal);
        Assert.Contains("old 1  fails  step 2", _out.ToString(), StringComparison.Ordinal);
        Assert.Contains("old commit named by hand by session:cli\n  1. Open /.\nchecked 3 times, 1 with another verdict (1 on these two commits), 0 without a verdict\n", _out.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("card", "proof-check", Card)]
    [InlineData("card", "proof", Card, "--old", "abc")]
    [InlineData("card", "prove")]
    public async Task A_wrong_line_is_refused(params string[] args)
    {
        Assert.Equal(2, await Run(new RoutedApi(), args));
        Assert.Contains("usage: sindri board card proof-check", _error.ToString(), StringComparison.Ordinal);
    }

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(args, Token);
    }

    private static string Json<T>(T value) => Encoding.UTF8.GetString(AwJson.Serialize(value, SliceHarness.Json));
}
