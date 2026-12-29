using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A read of the boards keeps the pills that stay, so VoiceOver keeps its place and a press in progress counts.</summary>
[Trait("Lane", "unit")]
public sealed class KeptPillsFlowTests : IDisposable
{
    private const string One = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";
    private const string Two = """{"id":"brd_2","name":"Later","columns":["To Do","Done"],"autoMove":false}""";
    private const string Three = """{"id":"brd_3","name":"Third","columns":["To Do"],"autoMove":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public KeptPillsFlowTests()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        _http = new HttpClient(_sindri);
        _tab = new BoardsViewModel(RemoteSindri.Client(_http, secrets, computer, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000));
        Boards(One, Two);
        _sindri.On("GET /sindri/boards/brd_1", Board(One));
        _sindri.On("GET /sindri/boards/brd_2", Board(Two));
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task A_read_keeps_every_pill_and_brings_its_words_up_to_date()
    {
        await _tab.Load();
        var (boards, pills) = (_tab.Boards.ToList(), _tab.Pills.ToList());

        _sindri.On("GET /sindri/boards/brd_1", Board(One, """{"card":{"id":"card_1","column":"In Progress","title":"Fix","version":1}}"""));
        await _tab.Load();

        Same(boards, _tab.Boards);
        Same(pills, _tab.Pills);
        Same(pills, _tab.Columns);
        Assert.Equal(["To Do 0", "In Progress 1"], _tab.Pills.Select(static p => p.Label), StringComparer.Ordinal);
        Assert.Equal([false, true], _tab.Pills.Select(static p => p.IsOn));
    }

    [Fact]
    public async Task A_board_that_comes_or_goes_keeps_the_other_pills_in_the_order_read()
    {
        await _tab.Load();
        var (first, second) = (_tab.Boards[0], _tab.Boards[1]);

        Boards(Three, One, Two);
        await _tab.Load();

        Assert.Equal(["Third", "Sprint", "Later"], _tab.Boards.Select(static p => p.Label), StringComparer.Ordinal);
        Same([first, second], [.. _tab.Boards.Skip(1)]);
        Assert.Equal([false, true, false], _tab.Boards.Select(static p => p.IsOn));

        Boards(Two, One);
        await _tab.Load();

        Same([second, first], _tab.Boards);
        Assert.Equal([false, true], _tab.Boards.Select(static p => p.IsOn));
    }

    [Fact]
    public async Task A_kept_pill_opens_the_board_and_the_column_it_names()
    {
        await _tab.Load();
        var (later, toDo) = (_tab.Boards[1], _tab.Pills[0]);

        await later.Open.Run();

        Assert.Same(later, _tab.Boards[1]);
        Assert.True(later.IsOn);
        Assert.Same(toDo, _tab.Pills[0]);
        Assert.Equal(["To Do 0", "Done 0"], _tab.Pills.Select(static p => p.Label), StringComparer.Ordinal);

        await _tab.Pills[1].Open.Run();
        await toDo.Open.Run();

        Assert.Equal("To Do is empty", _tab.Empty);
        Assert.Equal([true, false], _tab.Pills.Select(static p => p.IsOn));
    }

    private static string Board(string row, string cards = "") =>
        $$$"""{"boards":null,"board":{"board":{{{row}}},"cards":[{{{cards}}}],"prOnly":[],"leftBehind":0}}""";

    private static void Same(IReadOnlyList<PhoneChoice> expected, IReadOnlyList<PhoneChoice> shown)
    {
        Assert.Equal(expected.Count, shown.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Same(expected[i], shown[i]);
        }
    }

    private void Boards(params string[] rows) => _sindri.On("GET /sindri/boards", $$"""{"boards":[{{string.Join(',', rows)}}]}""");
}
