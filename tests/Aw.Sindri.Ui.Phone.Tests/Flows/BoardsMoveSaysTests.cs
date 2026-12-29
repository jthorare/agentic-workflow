using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>"Moving…" stands from the tap until the computer answers, the link goes or the person leaves the card.</summary>
[Trait("Lane", "unit")]
public sealed class BoardsMoveSaysTests : IDisposable
{
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress","Done"],"autoMove":false}""";
    private const string Board = $$$"""
        {"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"In Progress","title":"Fix the thing","version":3}},
        {"card":{"id":"card_2","column":"In Progress","title":"Other thing","version":1}}],"prOnly":[],"leftBehind":0}}
        """;

    private const string Read = "GET /sindri/boards/brd_1";
    private const string Post = "POST /sindri/board-cards/move";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public BoardsMoveSaysTests()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        _http = new HttpClient(_sindri);
        _tab = new BoardsViewModel(RemoteSindri.Client(_http, secrets, ComputerId.Create("studio").Value, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000));
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On(Read, Board);
        _sindri.On(Post, """{"card":{"id":"card_1","column":"To Do","title":"Fix the thing","version":4}}""");
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task It_stands_from_the_tap_until_the_computer_answers(bool refused)
    {
        await OpenCard();
        if (refused)
        {
            _sindri.Drop(Post);
        }

        var answer = _sindri.Hold(Post);
        var move = _tab.Cards[0].Moves[0].Open.Run();
        Assert.Equal(CardLabels.Moving, _tab.MovingLine);

        var read = _sindri.Hold(Read);
        answer.SetResult();
        await Until(() => _sindri.Calls.Count(static c => string.Equals(c, Read, StringComparison.Ordinal)) == 2);

        // the answer is here, the read after it is not
        Assert.Null(_tab.MovingLine);
        read.SetResult();
        await move;
        Assert.Null(_tab.MovingLine);
        Assert.Equal(refused, _tab.Refused.Text is not null);
    }

    [Fact]
    public async Task A_read_by_itself_keeps_it_and_a_second_tap_says_to_wait_beside_it()
    {
        await OpenCard();
        var answer = _sindri.Hold(Post);
        var moves = _tab.Cards[0].Moves;
        var move = moves[0].Open.Run();

        await _tab.Load();
        await moves[1].Open.Run();

        Assert.Equal((CardLabels.Moving, CardLabels.StillMoving), (_tab.MovingLine, _tab.Refused.Text));
        answer.SetResult();
        await move;
        Assert.Null(_tab.MovingLine);
    }

    // the server has moved the card before it answers, so the read by itself already lacks it
    [Fact]
    public async Task A_read_that_no_longer_has_the_card_keeps_it()
    {
        await OpenCard();
        var answer = _sindri.Hold(Post);
        var move = _tab.Cards[0].Moves[0].Open.Run();
        _sindri.On(Read, Board.Replace("\"card_1\",\"column\":\"In Progress\"", "\"card_1\",\"column\":\"To Do\"", StringComparison.Ordinal));

        await _tab.Load();

        Assert.Equal((true, CardLabels.Moving), (_tab.Panes.IsGone, _tab.MovingLine));
        answer.SetResult();
        await move;
    }

    [Theory]
    [InlineData("link lost")]
    [InlineData("page closed")]
    [InlineData("other card")]
    [InlineData("other column")]
    [InlineData("other tab")]
    [InlineData("left behind")]
    public async Task It_goes_and_no_read_brings_it_back(string how)
    {
        // why: the pill shows only when the board counts a PR left behind
        _sindri.On(Read, Board.Replace("\"leftBehind\":0", "\"leftBehind\":1", StringComparison.Ordinal));
        await OpenCard();
        var answer = _sindri.Hold(Post);
        var move = _tab.Cards[0].Moves[0].Open.Run();

        await Leave(how);
        Assert.Null(_tab.MovingLine);
        await _tab.Load();

        Assert.Null(_tab.MovingLine);
        answer.SetResult();
        await move;
        Assert.Null(_tab.MovingLine);
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 5000 && !done(); i++)
        {
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.True(done());
    }

    private Task Leave(string how)
    {
        switch (how)
        {
            case "link lost":
                ((IPhoneTab)_tab).LinkLost();
                break;
            case "page closed":
                return _tab.Panes.Back.Run();
            case "other card":
                _tab.Panes.Pick("card_2");
                break;
            case "other column":
                return _tab.Columns[0].Open.Run();
            case "left behind":
                return _tab.LeftBehind!.Open.Run();
            default:
                ((IPhoneTab)_tab).Shown(on: false);
                break;
        }

        return Task.CompletedTask;
    }

    private async Task OpenCard()
    {
        await _tab.Load();
        _tab.Panes.Pick("card_1");
        await _tab.Reading;
    }
}
