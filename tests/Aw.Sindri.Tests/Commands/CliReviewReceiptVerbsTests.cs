using System.Net;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Features.RecordReviewReceipt;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri review receipt write &lt;link&gt; [--json]' (issue 5222, position 03): posts the link only; Sindri builds the receipt. It never starts serve.</summary>
public sealed class CliReviewReceiptVerbsTests : IDisposable
{
    private const string Link = "https://github.com/acme/widgets/pull/7";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly ReviewReceipt _receipt = new(4242, 7, new string('b', 40), new string('c', 40), new string('a', 40), new string('d', 64), "reviewer-1", new string('e', 64));
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Write_posts_only_the_link_and_prints_the_receipt()
    {
        var api = Api(recorded: true);
        var launches = new List<bool>();

        var code = await Verbs(api, launches).Run(["write", Link], Token);

        Assert.Equal(0, code);
        Assert.Equal($"receipt recorded: {Link} at aaaaaaaaaaaa, diff dddddddddddd, reviewer reviewer-1 (authors unverified)\n", _out.ToString().ReplaceLineEndings("\n"));
        var call = Assert.Single(api.Calls);
        Assert.Equal(("POST", "/sindri/reviews/receipts"), (call.Method, call.Path));
        Assert.Equal(["link"], JsonDocument.Parse(call.Body!).RootElement.EnumerateObject().Select(p => p.Name), StringComparer.Ordinal);
        Assert.Equal([false], launches);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_already_recorded_receipt_says_so_and_json_prints_the_answer()
    {
        var code = await Verbs(Api(recorded: false)).Run(["write", Link], Token);
        var json = await Verbs(Api(recorded: false)).Run(["write", "--json", Link], Token);

        Assert.Equal((0, 0), (code, json));
        Assert.StartsWith("receipt already recorded: ", _out.ToString(), StringComparison.Ordinal);
        Assert.Contains("\"recorded\":false", _out.ToString(), StringComparison.Ordinal);
    }

    // review of #5463: the launch secret proves the launch; it goes as a header, never in the body
    [Fact, Trait("Lane", "unit")]
    public async Task The_launch_secret_is_sent_as_a_header_and_never_in_the_body()
    {
        var api = Api(recorded: true);

        _ = await Verbs(api, secret: "launch-proof-1").Run(["write", Link], Token);

        var call = Assert.Single(api.Calls);
        Assert.Equal("launch-proof-1", call.Headers["X-Sindri-Launch-Secret"]);
        Assert.DoesNotContain("launch-proof-1", call.Body, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Bad_arguments_exit_2_with_the_usage()
    {
        Assert.Equal(2, await Verbs(Api(recorded: true)).Run(["write"], Token));
        Assert.Equal(2, await Verbs(Api(recorded: true)).Run(["write", Link, "--bogus"], Token));
        Assert.Contains("review receipt write <link> [--json]", _error.ToString(), StringComparison.Ordinal);
    }

    private static RoutedApi Api(bool recorded) =>
        new RoutedApi().OnPost("/sindri/reviews/receipts", HttpStatusCode.OK, new RecordReviewReceiptResponse(_receipt, recorded));

    private ReviewReceiptVerbs Verbs(RoutedApi api, List<bool>? launches = null, string? secret = null)
    {
        var client = new ControlPlaneClient(_probe, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: false, Prover: false, Launch: "LCH-00000000000000000000000000000001"), InMemoryHumanTokenStore.WithToken(), _ => ValueTask.FromResult((RepoName?)null)), handler: api);
        return new ReviewReceiptVerbs(client, new Output(_out, _error, SliceHarness.Json), (launch, _) =>
        {
            launches?.Add(launch);
            return Task.FromResult<Error?>(null);
        }, name => name == "AW_SINDRI_LAUNCH_SECRET" ? secret : null);
    }
}
