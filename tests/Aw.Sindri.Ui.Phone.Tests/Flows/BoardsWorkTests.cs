using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw string is JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>How much the Boards tab builds for one read, counted in cards.</summary>
[Trait("Lane", "unit")]
public sealed class BoardsWorkTests : IDisposable
{
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";

    // one card to show in In Progress; four in To Do: two stored, one pull request with no card and one session with none
    private const string Board = $$$"""
        {"boards":null,"board":{"board":{{{Row}}},"cards":[
        {"card":{"id":"card_1","column":"In Progress","title":"Shown","version":1}},
        {"card":{"id":"card_2","column":"To Do","title":"Waits","version":1}},
        {"card":{"id":"card_3","column":"To Do","title":"Waits too","version":1}}],
        "prOnly":[{"column":"To Do","pr":{"pr":"o/r#4","title":"Old one","author":null,"url":null,"draft":false,"review":null,"ci":null,"conflict":null,"updatedAt":"2026-01-01T00:00:00Z"}}],
        "sessionOnly":[{"id":"ses_1","column":"To Do","title":"Loose agent"}],"leftBehind":0}}
        """;

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public BoardsWorkTests()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        _http = new HttpClient(_sindri);
        _tab = new BoardsViewModel(RemoteSindri.Client(_http, secrets, computer, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000));
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On("GET /sindri/boards/brd_1", Board);
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task A_read_builds_only_the_cards_it_shows_and_counts_the_other_columns()
    {
        await _tab.Load();

        Assert.Equal(["To Do 4", "In Progress 1"], _tab.Columns.Select(static c => c.Label), StringComparer.Ordinal);
        _ = Assert.Single(_tab.Cards);
        Assert.Equal(1, _tab.FactsBuilt);
    }

    [Fact]
    public async Task A_tap_on_a_column_builds_only_that_columns_cards()
    {
        await _tab.Load();
        var before = _tab.FactsBuilt;

        await _tab.Columns[0].Open.Run();

        Assert.Equal(4, _tab.Cards.Count);
        Assert.Equal(4, _tab.FactsBuilt - before);
    }
}
