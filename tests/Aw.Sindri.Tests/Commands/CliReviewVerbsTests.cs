using System.Net;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.SendReviewFix;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>The review verbs (#4859): 'review fix' is a thin client of the fix route; 'review post' waits for its route (#3099).</summary>
public sealed class CliReviewVerbsTests : IDisposable
{
    private const string Head = "0123456789abcdef0123456789abcdef01234567";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly string[] _fixParts = ["\"kind\":\"check\"", "\"text\":\"Retry budget never resets\"", $"\"head\":\"{Head}\""];
    private static readonly string[] _lineParts = ["\"kind\":\"line\"", "\"path\":\"src/Sync.cs\"", "\"line\":42", "\"side\":\"old\"", "\"item\":\"itm_x\""];
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IHumanTokenStore Human => InMemoryHumanTokenStore.WithToken();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private static SendReviewFixResponse Sent(string went = "babysitter") => new(ItemId.New(new SequentialIdGenerator()), Posted: true, PostCode: null, PostError: null, went, Session: null, FileError: null);

    private ReviewVerbs Verbs(RoutedApi api) =>
        new(new ControlPlaneClient(_probe, SliceHarness.Json, CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), Human, _ => ValueTask.FromResult((RepoName?)null)), handler: api),
            new Output(_out, _error, SliceHarness.Json), (_, _) => Task.FromResult<Kernel.Error?>(null));

    [Fact, Trait("Lane", "unit")]
    public async Task Review_fix_posts_the_text_to_the_PRs_fix_route_and_prints_the_item()
    {
        var api = new RoutedApi().OnPost("/sindri/reviews/acme/api/2071/fix", HttpStatusCode.OK, Sent());

        var code = await Verbs(api).Run(["review", "fix", "acme/api#2071", "Retry budget never resets", "--head", Head], Token);

        var call = api.Calls[^1];
        Assert.True(code == 0, $"error '{_error}' (Part of #4859)");
        Assert.Equal(("POST", "/sindri/reviews/acme/api/2071/fix"), (call.Method, call.Path));
        Assert.All(_fixParts, part => Assert.Contains(part, call.Body, StringComparison.Ordinal));
        Assert.Contains("fix task", _out.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Review_fix_sends_a_line_with_its_file_side_and_source()
    {
        var api = new RoutedApi().OnPost("/sindri/reviews/acme/api/7/fix", HttpStatusCode.OK, Sent());

        var code = await Verbs(api).Run(["review", "fix", "acme/api/7", "off by one", "--kind", "line", "--path", "src/Sync.cs", "--line", "42", "--side", "old", "--head", Head, "--item", "itm_x"], Token);

        var body = api.Calls[^1].Body;
        Assert.True(code == 0, $"error '{_error}' (Part of #4859)");
        Assert.All(_lineParts, part => Assert.Contains(part, body, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Review_fix_json_prints_the_routes_answer_untouched()
    {
        var api = new RoutedApi().OnPost("/sindri/reviews/acme/api/2071/fix", HttpStatusCode.OK, Sent("session"));

        var code = await Verbs(api).Run(["review", "fix", "acme/api#2071", "x", "--head", Head, "--json"], Token);

        Assert.True(code == 0 && _out.ToString().Contains("\"went\":\"session\"", StringComparison.Ordinal), $"out '{_out}' (Part of #4859)");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("nope")]
    [InlineData("acme/api#0")]
    [InlineData("acme#5")]
    public async Task A_PR_that_is_not_owner_repo_number_is_refused_with_the_usage(string pr)
    {
        var api = new RoutedApi();

        var code = await Verbs(api).Run(["review", "fix", pr, "text", "--head", Head], Token);

        Assert.True(code == 2 && _error.ToString().Contains("sindri review fix <pr> <text>", StringComparison.Ordinal) && api.Calls.Count == 0, $"error '{_error}' (Part of #4859)");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_head_that_is_not_40_hex_digits_is_refused_before_any_call()
    {
        var api = new RoutedApi();

        var code = await Verbs(api).Run(["review", "fix", "acme/api#5", "text", "--head", "abc"], Token);

        Assert.True(code == 2 && api.Calls.Count == 0, "a refused head still called the API or exited wrong (Part of #4859)");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Review_post_says_it_needs_the_post_route_and_calls_nothing()
    {
        var api = new RoutedApi();

        var code = await Verbs(api).Run(["review", "post", "acme/api#5", "approve", "looks good"], Token);

        Assert.True(code == 2 && _error.ToString().Contains("#3099", StringComparison.Ordinal) && api.Calls.Count == 0, $"error '{_error}' (Part of #4859)");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("sindri review fix <pr> <text>")]
    [InlineData("sindri review post <pr> <approve|request-changes> <text>")]
    public void Help_lists_the_review_verbs(string form) =>
        Assert.Single(Usage.Text.Split('\n').Select(static l => l.Trim().Replace("usage: ", string.Empty, StringComparison.Ordinal)), l => l.StartsWith(form, StringComparison.Ordinal));
}
