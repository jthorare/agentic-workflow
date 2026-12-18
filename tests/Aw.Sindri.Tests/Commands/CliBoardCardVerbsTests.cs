using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Host.Mcp;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// What 'sindri board card add|link|reopen|show' send and print (issue 5247): each write posts its request and prints the card's line, 'show' prints the source, the links
/// and the history, a link conflict exits nonzero with SND-CARD-001, and a bad shape is the usage.
/// </summary>
public sealed class CliBoardCardVerbsTests : IDisposable
{
    private const string Card = "crd_0123456789abcdef0123456789abcdef";
    private const string Pr = "jthorare/web#7";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly BoardCardRow _row = new(BoardCardId.From(Card), BoardId.From("brd_1"), "To Do", "Login times out", "AW-12", Pr, HandsOff: false, Version: 2, KnownInstants.Epoch,
        new BoardCardSource(BoardCardSource.Linear, "6f1c2a34-0b5d-4c8e-9a71-2d3e4f5a6b7c", "acme"));

    private static readonly string _written = Json(new BoardCardResponse(new CommandAccepted(CommandId.From(new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)), 12), _row, Changed: true));

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private static string Json<T>(T value) => Encoding.UTF8.GetString(AwJson.Serialize(value, SliceHarness.Json));

    private Task<int> Run(RoutedApi api, params string[] args) => Run(api, terminal: true, args);

    private async Task<int> Run(RoutedApi api, bool terminal, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json), stdoutIsTerminal: () => terminal).Run(args, Token);
    }

    private string Out => _out.ToString().ReplaceLineEndings("\n");

    private string Err => _error.ToString().ReplaceLineEndings("\n");

    [Fact, Trait("Lane", "unit")]
    public async Task Add_posts_the_board_the_title_and_the_issue_id_and_prints_the_cards_line()
    {
        var api = new RoutedApi().OnPostRaw("/sindri/board-cards", HttpStatusCode.OK, _written);

        var code = await Run(api, "card", "add", "brd_1", "--title", "Login times out", "--linear-issue", "6f1c2a34-0b5d-4c8e-9a71-2d3e4f5a6b7c", "--key", "AW-12");

        Assert.Equal((0, $"wrote {Card}  v2  To Do  Login times out  AW-12  {Pr}\n", string.Empty), (code, Out, Err));
        using var sent = JsonDocument.Parse(api.Calls[^1].Body!);
        Assert.Equal(("brd_1", "Login times out", "6f1c2a34-0b5d-4c8e-9a71-2d3e4f5a6b7c", "AW-12"),
            (sent.RootElement.GetProperty("board").GetString(), sent.RootElement.GetProperty("title").GetString(), sent.RootElement.GetProperty("linearIssue").GetString(), sent.RootElement.GetProperty("issueKey").GetString()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Link_posts_the_kind_the_reference_and_the_version_and_reopen_posts_the_reason()
    {
        var api = new RoutedApi().OnPostRaw("/sindri/board-cards/link", HttpStatusCode.OK, _written).OnPostRaw("/sindri/board-cards/reopen", HttpStatusCode.OK, _written);

        var linked = await Run(api, "card", "link", Card, "--pr", Pr, "--primary", "--from", "run:r1", "--version", "1");
        using var link = JsonDocument.Parse(api.Calls[^1].Body!);
        var reopened = await Run(api, "card", "reopen", Card, "--reason", "Reverted", "--revert-pr", "jthorare/web#9", "--json");
        using var reopen = JsonDocument.Parse(api.Calls[^1].Body!);

        Assert.Equal((0, 0), (linked, reopened));
        Assert.Equal((Card, "pr", Pr, true, "run:r1", 1L),
            (link.RootElement.GetProperty("card").GetString(), link.RootElement.GetProperty("kind").GetString(), link.RootElement.GetProperty("reference").GetString(),
                link.RootElement.GetProperty("primary").GetBoolean(), link.RootElement.GetProperty("from").GetString(), link.RootElement.GetProperty("version").GetInt64()));
        Assert.Equal(("Reverted", "jthorare/web#9"), (reopen.RootElement.GetProperty("reason").GetString(), reopen.RootElement.GetProperty("revertPr").GetString()));
        Assert.EndsWith(_written + "\n", Out, StringComparison.Ordinal);   // --json prints the route's body
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Show_prints_the_source_the_conflicts_the_links_and_the_history()
    {
        var card = _row with { Conflicts = [new BoardCardConflict("pr:jthorare/web#8", BoardCardId.From("crd_other"), KnownInstants.Epoch, From: null)] };
        BoardCardHistoryRow[] history =
        [
            new(card.Id, card.Board, 3, KnownInstants.Epoch, "human:cli", BoardCardChange.Added) { Title = "Login times out", Column = "To Do" },
            new(card.Id, card.Board, 4, KnownInstants.Epoch, "service:host", BoardCardChange.Linked, "pr:" + Pr, "run:r1"),
            new(card.Id, card.Board, 5, KnownInstants.Epoch, "service:host", BoardCardChange.Primary, "pr:" + Pr),
        ];
        var detail = BoardCardDetail.Of(card, history);
        var api = new RoutedApi().OnRaw("/sindri/board-cards/" + Card, HttpStatusCode.OK, Json(new GetBoardCardResponse(new AsOf(5, 5, KnownInstants.Epoch, Rebuilding: false, Stalled: false), card, detail.Links, detail.History)));

        var code = await Run(api, "card", "show", Card);

        Assert.Equal((0, string.Empty), (code, Err));
        Assert.Contains("source linear 6f1c2a34-0b5d-4c8e-9a71-2d3e4f5a6b7c (acme)", Out, StringComparison.Ordinal);
        Assert.Contains("conflict pr:jthorare/web#8 is held by the card crd_other (SND-CARD-001)", Out, StringComparison.Ordinal);
        Assert.Contains($"links (1)\n  pr {Pr}  primary", Out, StringComparison.Ordinal);
        Assert.Contains("history (3)", Out, StringComparison.Ordinal);
        Assert.Contains($"linked pr:{Pr} from run:r1  by service:host", Out, StringComparison.Ordinal);
        Assert.Contains($"primary PR {Pr}  by service:host", Out, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false, null, "?fence=1")]          // a pipe: fenced
    [InlineData(true, null, "")]                   // a terminal: plain
    [InlineData(false, "--no-fence", "")]          // the owner's own pipe
    [InlineData(true, "--fence", "?fence=1")]
    public async Task Show_asks_for_the_fence_whenever_stdout_is_not_a_terminal(bool terminal, string? flag, string query)
    {
        var detail = BoardCardDetail.Of(_row, [new(_row.Id, _row.Board, 3, KnownInstants.Epoch, "human:cli", BoardCardChange.Added) { Title = _row.Title, Column = _row.Column }]);
        var body = Json(new GetBoardCardResponse(new AsOf(3, 3, KnownInstants.Epoch, Rebuilding: false, Stalled: false), _row, detail.Links, detail.History));
        var api = new RoutedApi().OnRaw("/sindri/board-cards/" + Card, HttpStatusCode.OK, body);
        string[] args = flag is null ? ["card", "show", Card] : ["card", "show", Card, flag];

        var code = await Run(api, terminal, args);

        Assert.Equal((0, string.Empty), (code, Err));
        var read = api.Calls[^1];
        Assert.Equal(("GET", "/sindri/board-cards/" + Card, query), (read.Method, read.Path, read.Query));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Show_keeps_a_fenced_primary_pr_target_intact_in_history()
    {
        BoardCardHistoryRow[] history =
        [
            new(_row.Id, _row.Board, 3, KnownInstants.Epoch, "human:cli", BoardCardChange.Added) { Title = _row.Title, Column = _row.Column },
            new(_row.Id, _row.Board, 4, KnownInstants.Epoch, "service:host", BoardCardChange.Linked, "pr:" + Pr, "run:r1"),
            new(_row.Id, _row.Board, 5, KnownInstants.Epoch, "service:host", BoardCardChange.Primary, "pr:" + Pr),
        ];
        var detail = BoardCardDetail.Of(_row, history);
        using var plain = JsonDocument.Parse(Json(new GetBoardCardResponse(new AsOf(5, 5, KnownInstants.Epoch, Rebuilding: false, Stalled: false), _row, detail.Links, detail.History)));
        var fenced = McpFencing.Apply(plain.RootElement, FencePlan.BoardCard).GetRawText();
        var api = new RoutedApi().OnRaw("/sindri/board-cards/" + Card, HttpStatusCode.OK, fenced);

        var code = await Run(api, terminal: false, "card", "show", Card);

        Assert.Equal((0, string.Empty, "?fence=1"), (code, Err, api.Calls[^1].Query));
        Assert.Contains($"primary PR <untrusted source=\"sindri:board\">pr:{Pr}</untrusted>  by service:host", Out, StringComparison.Ordinal);
        Assert.DoesNotContain("primary PR board\">pr:", Out, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_link_conflict_prints_its_code_and_exits_nonzero()
    {
        var api = new RoutedApi().OnPostRaw("/sindri/board-cards/link", HttpStatusCode.Conflict, """{"type":"about:blank","title":"SND-CARD-001","status":409,"detail":"pr:jthorare/web#7 is linked to the card crd_other"}""");

        var code = await Run(api, "card", "link", Card, "--pr", Pr);

        Assert.NotEqual(0, code);
        Assert.Equal(string.Empty, Out);
        Assert.Contains("SND-CARD-001", Err, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("card", "add", "brd_1")]
    [InlineData("card", "link", "crd_1")]
    [InlineData("card", "link", "crd_1", "--pr", "o/r#1", "--run", "r1")]
    [InlineData("card", "link", "crd_1", "--pr", "o/r#1", "--version", "x")]
    [InlineData("card", "reopen", "crd_1")]
    [InlineData("card", "show")]
    [InlineData("card", "show", "crd_1", "--primary")]
    [InlineData("card", "show", "crd_1", "--fence", "--no-fence")]
    [InlineData("card", "drop", "crd_1")]
    public async Task A_bad_shape_is_the_usage_and_sends_nothing(params string[] args)
    {
        var api = new RoutedApi();

        var code = await Run(api, args);

        Assert.NotEqual(0, code);
        Assert.Empty(api.Calls);
        Assert.Contains("usage: sindri board card add <board> --title <text>", Err, StringComparison.Ordinal);
    }

    private static readonly string[] _usageForms =
    [
        "sindri board card add <board> --title <text>",
        "sindri board card link <card>",
        "sindri board card reopen <card> --reason <text>",
        "sindri board card show <card>",
    ];

    [Fact, Trait("Lane", "unit")]
    public void Usage_names_the_card_verbs() =>
        Assert.All(_usageForms, static form => Assert.Contains(form, Usage.Text, StringComparison.Ordinal));
}
