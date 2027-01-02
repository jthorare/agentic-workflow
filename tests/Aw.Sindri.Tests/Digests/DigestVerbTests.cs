using System.Net;
using Aw.Context.Core.Trust;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.GetDigest;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Commands;

namespace Aw.Sindri.Tests.Digests;

/// <summary>'sindri digest': the line parser, the '?fence=1' query for JSON and piped runs, and the text with its links.</summary>
[Lane(TestLane.Unit)]
public sealed class DigestVerbTests : IDisposable
{
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    [Fact]
    public void The_flags_parse_and_anything_else_does_not()
    {
        Assert.Equal((false, null), DigestVerb.Parse(["digest"]));
        Assert.Equal((true, true), DigestVerb.Parse(["digest", "--json", "--fence"]));
        Assert.Equal((false, false), DigestVerb.Parse(["digest", "--no-fence"]));
        Assert.Null(DigestVerb.Parse(["digest", "today"]));
    }

    [Fact]
    public void Off_with_nothing_delivered_says_how_to_turn_it_on() =>
        Assert.Equal("digest off (turn it on: sindri profile set digest.enabled true)\nnothing delivered yet\n", DigestVerb.Text(new GetDigestResponse(Enabled: false, Timezone: null, NextDue: null, Latest: null)));

    [Fact]
    public void A_digest_prints_its_lines_by_project_with_their_links() =>
        Assert.Equal(
            string.Join('\n',
                "digest on, next 2026-06-02 09:00 UTC (America/Los_Angeles)",
                "delivered 2026-06-01 09:00 UTC, since 2026-05-31 09:00 UTC",
                "web",
                "  decision  Which one?  (new)  item/ITM-1",
                "no project",
                "  failure   index-sync failed  (3 times)  service/index-sync",
                "  recovered Workflow nightly works again  (new)  workflow/nightly",
                "2 more not shown",
                string.Empty),
            DigestVerb.Text(Delivered()));

    [Fact]
    public void Control_sequences_in_titles_are_escaped()
    {
        var text = DigestVerb.Text(Delivered("Ignore this\u001b[31m"));

        Assert.Contains("Ignore this\\x1B[31m", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', text);
    }

    // why: 70 zero-width characters stay under the limit once escaped but not with the fence around them; 100 pass it on their own
    [Theory]
    [InlineData(70)]
    [InlineData(100)]
    public void A_long_fenced_title_or_project_is_cut_inside_its_fence(int hidden)
    {
        var title = new string('\u200B', hidden) + "end";

        var text = DigestVerb.Text(Delivered(Fenced(title), Fenced(title)));

        var line = Fenced(SafeText.Line(SafeText.Escape(title), 600));
        Assert.Contains("\n" + line + "\n  decision  " + line + "  (new)  item/ITM-1\n", text, StringComparison.Ordinal);
    }

    private static string Fenced(string text) => UntrustedFence.Wrap("sindri:digest", author: null, text);

    [Theory]
    [InlineData(true, new[] { "digest", "--json", "--fence" }, "/sindri/digest?fence=1")]
    [InlineData(false, new[] { "digest", "--json" }, "/sindri/digest?fence=1")]
    [InlineData(false, new[] { "digest", "--json", "--no-fence" }, "/sindri/digest")]
    [InlineData(true, new[] { "digest" }, "/sindri/digest")]
    [InlineData(false, new[] { "digest" }, "/sindri/digest?fence=1")]
    public async Task Run_requests_server_fencing_when_fenced_for_both_json_and_text(bool terminal, string[] args, string expectedPath)
    {
        using var api = new RoutedApi().On("/sindri/digest", HttpStatusCode.OK, Delivered());
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);

        var code = await new DigestVerb(client, new Output(_out, _error, SliceHarness.Json), stdoutIsTerminal: () => terminal).Run(args, Token);

        Assert.Equal(0, code);
        var call = Assert.Single(api.Calls);
        Assert.Equal(expectedPath, call.Path + call.Query);
    }

    private static GetDigestResponse Delivered(string decision = "Which one?", string project = "web")
    {
        var at = DigestRig.At("2026-06-01T09:00:00Z");
        DigestGroup[] groups =
        [
            new(project, [new DigestEntry("a", decision, Repo: null, at, "item/ITM-1", New: true)], [], []),
            new(Project: null, [], [new DigestEntry("f", "index-sync failed", Repo: null, at, "service/index-sync", New: false, Failures: 3)],
                [new DigestEntry("workflow:nightly", "Workflow nightly works again", Repo: null, at, "workflow/nightly", New: true)]),
        ];
        return new GetDigestResponse(Enabled: true, "America/Los_Angeles", at.AddDays(1), new DigestView(at, at, at.AddDays(-1), groups, Omitted: 2));
    }
}
