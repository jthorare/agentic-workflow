using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>What 'sindri board archive|delete' sends and prints: posts archived=true (or false with --restore) to POST /sindri/boards/{board}/archive.</summary>
public sealed class CliBoardArchiveVerbTests : IDisposable
{
    private const string Route = "/sindri/boards/brd_1/archive";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly string _archived = Encoding.UTF8.GetString(AwJson.Serialize(
        new ArchiveBoardResponse(new BoardRow(BoardId.From("brd_1"), "Sprint 12", DefaultBoard.Columns, "jthorare/web", KnownInstants.Epoch, Archived: true), Sequence: 15),
        SliceHarness.Json));
    private static readonly string _restored = Encoding.UTF8.GetString(AwJson.Serialize(
        new ArchiveBoardResponse(new BoardRow(BoardId.From("brd_1"), "Sprint 12", DefaultBoard.Columns, "jthorare/web", KnownInstants.Epoch, Archived: false), Sequence: 16),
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

    [Theory, Trait("Lane", "unit")]
    [InlineData("archive")]
    [InlineData("delete")]
    public async Task Archive_and_delete_post_archived_true_and_print_summary(string verb)
    {
        var api = new RoutedApi().OnPostRaw(Route, HttpStatusCode.OK, _archived);

        var code = await Run(api, verb, "brd_1");

        Assert.Equal((0, "archived brd_1 (Sprint 12)\n", string.Empty), (code, Out, Err));
        var post = api.Calls[^1];
        Assert.Equal(("POST", Route), (post.Method, post.Path));
        using var sent = JsonDocument.Parse(post.Body!);
        Assert.True(sent.RootElement.GetProperty("archived").GetBoolean());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Archive_restore_posts_archived_false_and_prints_restored_summary()
    {
        var api = new RoutedApi().OnPostRaw(Route, HttpStatusCode.OK, _restored);

        var code = await Run(api, "archive", "brd_1", "--restore");

        Assert.Equal((0, "restored brd_1 (Sprint 12)\n", string.Empty), (code, Out, Err));
        var post = api.Calls[^1];
        using var sent = JsonDocument.Parse(post.Body!);
        Assert.False(sent.RootElement.GetProperty("archived").GetBoolean());
    }
}
