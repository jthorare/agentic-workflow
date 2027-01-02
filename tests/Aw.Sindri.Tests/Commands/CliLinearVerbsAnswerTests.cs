using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// What 'sindri linear show|comment|reply|edit' do with the routes' answers (boards spec D5). Every answer here is a route's own recorded body, read from the API goldens ('Golden/Api/linear-issue', 'linear-comment',
/// 'linear-change'; the golden tests keep those files equal to what the routes serve), never a record this test builds: a verb that reads a 200 as the wrong type, or misses the 409, fails here.
/// </summary>
public sealed class CliLinearVerbsAnswerTests : IDisposable
{
    private const string Issue = "/sindri/linear/issues/ENG-12";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private static string Served(string slug, string scenario) => File.ReadAllText(Golden.SourcePath(typeof(CliLinearVerbsAnswerTests).Assembly, ApiGolden.PathOf(slug, scenario)));

    private static RoutedApi Api() => new RoutedApi().OnRaw(Issue, HttpStatusCode.OK, Served("linear-issue", "full"));

    private async Task<int> Run(RoutedApi api, string[] args, bool terminal = true)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new LinearVerbs(client, new Output(_out, _error, SliceHarness.Json), stdoutIsTerminal: () => terminal).Run(args, Token);
    }

    private string Out => _out.ToString().ReplaceLineEndings("\n");

    private string Err => _error.ToString().ReplaceLineEndings("\n");

    [Fact, Trait("Lane", "unit")]
    public async Task An_edit_the_route_applied_says_so_and_exits_0()
    {
        var api = Api().OnPostRaw(Issue + "/change", HttpStatusCode.OK, Served("linear-change", "applied"));

        var code = await Run(api, ["edit", "ENG-12", "--title", "New title"]);

        Assert.Equal((0, "edited ENG-12\n", string.Empty), (code, Out, Err));
        var post = api.Calls[^1];
        Assert.Equal(("POST", Issue + "/change"), (post.Method, post.Path));
        using var sent = JsonDocument.Parse(post.Body!);
        Assert.Equal("Retry budget for the sync worker", sent.RootElement.GetProperty("opened").GetProperty("title").GetString());   // the title the verb just read
        Assert.Equal("New title", sent.RootElement.GetProperty("set").GetProperty("title").GetString());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("applied", "")]
    [InlineData("already-applied", "")]
    [InlineData("applied-store-failed", "warning SND-LINEAR-013: Linear has it, but Sindri didn't store it; don't send it again\n")]
    public async Task An_applied_edit_under_json_prints_the_routes_body(string scenario, string notice)
    {
        var served = Served("linear-change", scenario);
        var api = Api().OnPostRaw(Issue + "/change", HttpStatusCode.OK, served);

        var code = await Run(api, ["edit", "ENG-12", "--description", "New words", "--json"]);

        Assert.Equal((0, served.ReplaceLineEndings("\n") + "\n", notice), (code, Out, Err));
    }

    // why: an edit or a comment whose event Sindri couldn't record is in Linear (#5485); a second send would double the comment
    [Theory, Trait("Lane", "unit")]
    [InlineData("edit", "linear-change", "/change", "edited ENG-12\n")]
    [InlineData("comment", "linear-comment", "/comments", "commented on ENG-12 (00000000-0000-4000-8000-0000000000f3)\n")]
    public async Task A_write_Sindri_kept_no_record_of_is_done_and_says_not_to_send_it_again(string verb, string slug, string route, string line)
    {
        var served = Served(slug, "applied").TrimEnd();
        var warned = served.Contains("\"warning\": null", StringComparison.Ordinal)
            ? served.Replace("\"warning\": null", "\"warning\": \"SND-API-001\"", StringComparison.Ordinal)
            : served[..^1].TrimEnd() + ""","warning":"SND-API-001"}""";
        var api = Api().OnPostRaw(Issue + route, HttpStatusCode.OK, warned);
        string[] args = verb == "edit" ? ["edit", "ENG-12", "--title", "New title"] : ["comment", "ENG-12", "Agreed."];

        var code = await Run(api, args);

        Assert.Equal((0, line, "warning SND-API-001: Linear has it, but Sindri didn't record it; don't send it again\n"), (code, Out, Err));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_field_that_changed_on_linear_is_exit_1_with_the_conflict_code_and_nothing_on_stdout(bool json)
    {
        var api = Api().OnPostRaw(Issue + "/change", HttpStatusCode.Conflict, Served("linear-change", "conflict"));
        string[] args = json ? ["edit", "ENG-12", "--title", "New title", "--json"] : ["edit", "ENG-12", "--title", "New title"];

        var code = await Run(api, args);

        Assert.Equal((1, string.Empty, "SND-LINEAR-409 ENG-12 changed in Linear at 10:01; nothing was sent\n"), (code, Out, Err));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("bad-value", HttpStatusCode.BadRequest, "SND-LINEAR-006")]
    [InlineData("no-write-key", HttpStatusCode.Forbidden, "SND-LINEAR-002")]
    [InlineData("unknown", HttpStatusCode.GatewayTimeout, "SND-LINEAR-011")]
    public async Task Any_other_refusal_of_an_edit_keeps_exit_2_and_its_fix(string scenario, HttpStatusCode status, string code)
    {
        var api = Api().OnPostRaw(Issue + "/change", status, Served("linear-change", scenario));

        var exit = await Run(api, ["edit", "ENG-12", "--title", "New title"]);

        Assert.Equal((2, string.Empty), (exit, Out));
        Assert.StartsWith(code + " ", Err, StringComparison.Ordinal);
        Assert.Contains("(fix:", Err, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("applied")]
    [InlineData("applied-slow")]
    public async Task A_comment_the_route_took_names_the_new_comment(string scenario)
    {
        var api = Api().OnPostRaw(Issue + "/comments", HttpStatusCode.OK, Served("linear-comment", scenario));

        var code = await Run(api, ["comment", "ENG-12", "Agreed."]);

        Assert.Equal((0, "commented on ENG-12 (00000000-0000-4000-8000-0000000000f3)\n", string.Empty), (code, Out, Err));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_reply_sends_the_parent_and_reads_the_same_answer()
    {
        var api = Api().OnPostRaw(Issue + "/comments", HttpStatusCode.OK, Served("linear-comment", "applied"));

        var code = await Run(api, ["reply", "ENG-12", "00000000-0000-4000-8000-0000000000f2", "Agreed."]);

        Assert.Equal((0, "replied on ENG-12 (00000000-0000-4000-8000-0000000000f3)\n", string.Empty), (code, Out, Err));
        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        Assert.Equal(("00000000-0000-4000-8000-0000000000f2", "Agreed."), (sent.RootElement.GetProperty("parentId").GetString(), sent.RootElement.GetProperty("body").GetString()));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false, null, "?fence=1")]          // a pipe: fenced
    [InlineData(true, null, "")]                    // a terminal: plain
    [InlineData(false, "--no-fence", "")]           // the owner's own pipe
    [InlineData(true, "--fence", "?fence=1")]
    public async Task Show_asks_for_the_fence_whenever_stdout_is_not_a_terminal(bool terminal, string? flag, string query)
    {
        var api = Api();
        string[] args = flag is null ? ["show", "ENG-12"] : ["show", "ENG-12", flag];

        var code = await Run(api, args, terminal);

        Assert.Equal((0, string.Empty), (code, Err));
        var read = api.Calls[^1];
        Assert.Equal(("GET", Issue, query), (read.Method, read.Path, read.Query));
        Assert.StartsWith("ENG-12  Retry budget for the sync worker\n", Out, StringComparison.Ordinal);
        Assert.EndsWith("\n", Out, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Show_prints_a_fenced_answer_with_its_fence(bool json)
    {
        var served = Served("linear-issue", "session");   // the route's fenced body: what fence=1 answers
        var api = new RoutedApi().OnRaw(Issue, HttpStatusCode.OK, served);
        string[] args = json ? ["show", "ENG-12", "--json"] : ["show", "ENG-12"];

        var code = await Run(api, args, terminal: false);

        Assert.Equal((0, string.Empty), (code, Err));
        Assert.Contains(json ? "\"title\": \"<untrusted source=\\\"sindri:linear\\\">" : "ENG-12  <untrusted source=\"sindri:linear\">", Out, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_read_before_an_edit_is_never_fenced_so_the_opened_values_are_the_stored_ones()
    {
        var api = Api().OnPostRaw(Issue + "/change", HttpStatusCode.OK, Served("linear-change", "applied"));

        _ = await Run(api, ["edit", "ENG-12", "--title", "New title"], terminal: false);

        Assert.Equal(string.Empty, Assert.Single(api.Calls, static c => c.Method == "GET" && c.Path == Issue).Query);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("edit", "ENG-12", "--title", "x", "--fence")]
    [InlineData("comment", "ENG-12", "text", "--no-fence")]
    [InlineData("show", "ENG-12", "--fence", "--no-fence")]
    public async Task A_fence_flag_on_a_write_or_both_at_once_is_the_usage_error_and_calls_nothing(params string[] args)
    {
        var api = Api();

        var code = await Run(api, args);

        Assert.Equal(2, code);
        Assert.Contains("usage: sindri linear", Err, StringComparison.Ordinal);
        Assert.Empty(api.Calls);
    }
}
