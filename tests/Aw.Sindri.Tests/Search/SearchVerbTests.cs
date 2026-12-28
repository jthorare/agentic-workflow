using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Features.Search;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Commands;

namespace Aw.Sindri.Tests.Search;

/// <summary>'sindri search &lt;words&gt;' (issue 6088): the words, the fence for a reader that is not a person, the lines, and no start of serve.</summary>
[Lane(TestLane.Unit)]
public sealed class SearchVerbTests : IDisposable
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

    [Theory]
    [InlineData(true, new[] { "search", "audit", "log" }, "/sindri/search?q=audit%20log")]
    [InlineData(false, new[] { "search", "#12" }, "/sindri/search?q=%2312&fence=1")]
    [InlineData(true, new[] { "search", "eng-12", "--fence", "--json" }, "/sindri/search?q=eng-12&fence=1")]
    [InlineData(false, new[] { "search", "eng-12", "--no-fence" }, "/sindri/search?q=eng-12")]
    public async Task The_words_are_sent_and_a_reader_that_is_not_a_terminal_asks_for_the_fence(bool terminal, string[] args, string expectedPath)
    {
        using var api = new RoutedApi().On("/sindri/search", HttpStatusCode.OK, new SearchResponse([], [], []));

        var code = await Run(api, terminal, args);

        Assert.Equal(0, code);
        var call = Assert.Single(api.Calls);
        Assert.Equal(expectedPath, call.Path + call.Query);
    }

    [Theory]
    [InlineData(new object[] { new[] { "search" } })]
    [InlineData(new object[] { new[] { "search", "--json" } })]
    [InlineData(new object[] { new[] { "search", "audit", "--all" } })]
    public void No_words_or_an_unknown_flag_does_not_parse(string[] args) => Assert.Null(SearchVerb.Parse(args));

    [Fact]
    public void Each_result_is_one_line_and_a_source_that_failed_is_named() =>
        Assert.Equal(
            "acme/app#12  Retry the upload  https://github.com/acme/app/pull/12\nENG-12  [In Progress] Delete the logs\ncould not read: issues\n",
            SearchVerb.Text(new SearchResponse(
                [new SearchPullView("acme/app", 12, "Retry the upload", "https://github.com/acme/app/pull/12")],
                [new SearchIssueView("ENG-12", "Delete the logs", "In Progress", Url: null)],
                ["issues"])));

    [Fact]
    public void A_source_that_failed_is_not_reported_as_nothing_found() =>
        Assert.Equal("could not read: issues\n", SearchVerb.Text(new SearchResponse([], [], ["issues"])));

    [Fact]
    public void A_fenced_title_that_grows_when_escaped_keeps_its_closing_tag()
    {
        var title = "<untrusted source=\"sindri:search\">" + new string('\u001b', 300) + "</untrusted>";

        var text = SearchVerb.Text(new SearchResponse([new SearchPullView("acme/app", 12, title, Url: null)], [], []));

        Assert.EndsWith("</untrusted>\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_found_says_so() => Assert.Equal("nothing found\n", SearchVerb.Text(new SearchResponse([], [], [])));

    [Fact]
    public async Task A_text_over_the_limit_is_refused_before_it_is_sent()
    {
        using var api = new RoutedApi();

        var code = await Run(api, terminal: true, ["search", new string('a', 501)]);

        Assert.NotEqual(0, code);
        Assert.Empty(api.Calls);
        Assert.Contains("500", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_serve_down_it_says_why_and_asks_nothing()
    {
        using var api = new RoutedApi();

        var code = await Run(api, terminal: true, ["search", "audit"], SindriErrors.InvalidInput.With("not running"));

        Assert.NotEqual(0, code);
        Assert.Empty(api.Calls);
    }

    private async Task<int> Run(RoutedApi api, bool terminal, string[] args, Error? down = null)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        var verb = new SearchVerb(client, new Output(_out, _error, SliceHarness.Json), _ => Task.FromResult(down), () => terminal);
        return await verb.Run(args, Token);
    }
}
