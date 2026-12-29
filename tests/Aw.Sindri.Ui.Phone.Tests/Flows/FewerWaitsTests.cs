using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>What a page asks the computer at once, so that it is filled after fewer round trips.</summary>
[Trait("Lane", "unit")]
public sealed class FewerWaitsTests : IDisposable
{
    private const string List = "GET /sindri/boards";
    private const string First = "GET /sindri/boards/brd_1";
    private const string Second = "GET /sindri/boards/brd_2";

    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;

    public FewerWaitsTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _sindri.On(List, $$"""{"boards":[{{Row("brd_1")}}]}""");
        _sindri.On(First, Board("brd_1", "First card"));
        _sindri.On(Second, Board("brd_2", "Second card"));
    }

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }

    [Fact]
    public async Task A_first_read_of_the_boards_names_the_board_from_the_list()
    {
        var held = _sindri.Hold(List);

        var loading = Boards().Load();

        Assert.Equal([List], _sindri.Calls, StringComparer.Ordinal);
        held.SetResult();
        await loading;
        Assert.Equal([List, First], _sindri.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_later_read_asks_for_the_shown_board_beside_the_list()
    {
        var boards = Boards();
        await boards.Load();
        _sindri.Calls.Clear();
        _sindri.On(First, Board("brd_1", "New card"));
        var held = _sindri.Hold(List);

        var loading = boards.Load();

        Assert.Equal([List, First], _sindri.Calls, StringComparer.Ordinal);
        held.SetResult();
        await loading;
        Assert.Equal(2, _sindri.Calls.Count);
        Assert.Equal("New card", Assert.Single(boards.Cards).Title);
    }

    [Fact]
    public async Task A_shown_board_that_left_the_list_gives_way_to_the_one_the_list_names()
    {
        var boards = Boards();
        await boards.Load();
        _sindri.Calls.Clear();
        _sindri.On(List, $$"""{"boards":[{{Row("brd_2")}}]}""");

        await boards.Load();

        Assert.Equal([List, First, Second], _sindri.Calls, StringComparer.Ordinal);
        Assert.Equal("Second card", Assert.Single(boards.Cards).Title);
    }


    private static string Row(string id) => $$"""{"id":"{{id}}","name":"Sprint","columns":["In Progress"],"autoMove":false}""";

    private static string Board(string id, string title) =>
        $$$"""{"boards":null,"board":{"board":{{{Row(id)}}},"cards":[{"card":{"id":"card_{{{id}}}","column":"In Progress","title":"{{{title}}}","version":1}}],"prOnly":[],"leftBehind":0}}""";


    private BoardsViewModel Boards() => new(_api, static () => RemoteSindri.Address(5000), doors: null, _clock);
}
