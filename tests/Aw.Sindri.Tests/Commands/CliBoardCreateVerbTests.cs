using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>What 'sindri board create' sends and prints (issue 5044): the name and repo go to POST /sindri/boards, the new board prints as one line or as the route's body, and a refusal exits 2 with its code.</summary>
public sealed class CliBoardCreateVerbTests : IDisposable
{
    private const string Route = "/sindri/boards";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly string _served = Encoding.UTF8.GetString(AwJson.Serialize(
        new CreateBoardResponse(
            new CommandAccepted(CommandId.From(new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)), 12),
            new BoardRow(BoardId.From("brd_1"), "Sprint 12", DefaultBoard.Columns, "jthorare/web", KnownInstants.Epoch)),
        SliceHarness.Json));

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(args, Token);
    }

    private string Out => _out.ToString().ReplaceLineEndings("\n");

    private string Err => _error.ToString().ReplaceLineEndings("\n");

    [Fact, Trait("Lane", "unit")]
    public async Task Create_posts_the_name_and_repo_and_prints_the_new_boards_line()
    {
        var api = new RoutedApi().OnPostRaw(Route, HttpStatusCode.OK, _served);

        var code = await Run(api, "create", "Sprint 12", "--repo", "web");

        Assert.Equal((0, "made brd_1  Sprint 12  [Backlog | To Do | In Progress | Drafts | In Review | Done]  jthorare/web\n", string.Empty), (code, Out, Err));
        var post = api.Calls[^1];
        Assert.Equal(("POST", Route), (post.Method, post.Path));
        using var sent = JsonDocument.Parse(post.Body!);
        Assert.Equal(("Sprint 12", "web"), (sent.RootElement.GetProperty("name").GetString(), sent.RootElement.GetProperty("repo").GetString()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Create_posts_the_columns_split_at_their_commas()
    {
        var api = new RoutedApi().OnPostRaw(Route, HttpStatusCode.OK, _served);

        var code = await Run(api, "create", "Bugs", "--columns", "Backlog,Address review, Done");

        Assert.Equal((0, string.Empty), (code, Err));
        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        Assert.Equal(["Backlog", "Address review", " Done"], sent.RootElement.GetProperty("columns").EnumerateArray().Select(static c => c.GetString()!), StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("--columns")]
    [InlineData("--columns", "--json")]
    [InlineData("--columns", "A,B", "--columns", "C,D")]
    public async Task Columns_without_a_value_or_given_twice_is_a_usage_error(params string[] flags)
    {
        var api = new RoutedApi().OnPostRaw(Route, HttpStatusCode.OK, _served);

        var code = await Run(api, ["create", "Bugs", .. flags]);

        Assert.Equal(2, code);
        Assert.Contains("usage: sindri", Err, StringComparison.Ordinal);
        Assert.Empty(api.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Create_under_json_prints_the_routes_body()
    {
        var api = new RoutedApi().OnPostRaw(Route, HttpStatusCode.OK, _served);

        var code = await Run(api, "create", "Sprint 12", "--json");

        Assert.Equal((0, _served + "\n", string.Empty), (code, Out, Err));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_taken_name_prints_the_conflict_and_exits_nonzero()
    {
        var api = new RoutedApi().OnPostRaw(Route, HttpStatusCode.Conflict, """{"type":"about:blank","title":"SND-BOARD-409","status":409,"detail":"A board named 'Sprint 12' already exists for jthorare/web"}""");

        var code = await Run(api, "create", "Sprint 12", "--repo", "web");

        Assert.NotEqual(0, code);
        Assert.Equal(string.Empty, Out);
        Assert.Contains("SND-BOARD-409", Err, StringComparison.Ordinal);
    }
}
