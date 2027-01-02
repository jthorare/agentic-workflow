using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A card's question is answered on its page, with the checks that Needs You makes.</summary>
[Trait("Lane", "unit")]
public sealed class CardAnswerFlowTests : IDisposable
{
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly FakeAppLock _owner = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;
    private readonly NeedsYouDoor _door = new();
    private readonly BoardsViewModel _tab;
    private int _left;

    public CardAnswerFlowTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _tab = new BoardsViewModel(api, Address, new BoardDoors(static (_, _) => { }, _door), _clock);
        _door.Tab = new NeedsYouViewModel(api, Address, _owner, _clock);
        _door.Show = () => _left++;
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On("GET /sindri/board-cards/card_1", """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","reason":"none"}}""");
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task One_tap_on_a_choice_answers_after_the_owner_check_and_Boards_stays()
    {
        var card = await Open("DEC-1");
        var approve = card.Waiting!.Choices.Single(static c => c.IsYes);
        Waits.Decisions(_sindri, risky: true);

        await approve.Send.Run();

        Assert.Equal(["Approve: Title of DEC-1"], _owner.Reasons, StringComparer.Ordinal);
        Assert.Equal([Waits.Answer("DEC-1")], Sent, StringComparer.Ordinal);
        Assert.Equal((null, 0), (card.Waiting, _left));
    }

    [Fact]
    public async Task A_refused_owner_check_sends_nothing_and_the_question_stays()
    {
        var card = await Open("DEC-1");
        _owner.Passes = false;

        await card.Waiting!.Choices.Single(static c => c.IsYes).Send.Run();

        Assert.Empty(Sent);
        Assert.NotNull(card.Waiting);
    }

    [Fact]
    public async Task An_answer_to_a_question_that_went_meanwhile_is_not_sent_and_the_board_says_so()
    {
        var card = await Open("DEC-1");
        ((IPhoneTab)_tab).Shown(on: true);
        var approve = card.Waiting!.Choices.Single(static c => c.IsYes);
        Waits.Decisions(_sindri, risky: true);
        await _door.Tab!.Load();

        await approve.Send.Run();

        Assert.Empty(Sent);
        Assert.Equal(PhoneLabels.CardGone, _tab.Refused.Text);
        ((IPhoneTab)_tab).Shown(on: false);
    }

    // why: the badge says 1 before and after
    [Fact]
    public async Task Another_question_in_the_place_of_the_first_takes_its_answers_along()
    {
        var card = await Open("DEC-1", "DEC-2");
        Assert.Equal("Title of DEC-1", card.Waiting?.Title);

        Waits.Decisions(_sindri, risky: true, "DEC-2");
        await _door.Tab!.Load();

        Assert.Equal("Title of DEC-2", card.Waiting?.Title);
    }

    [Fact]
    public async Task A_tap_on_a_column_takes_the_sheet_off_and_moves_the_card()
    {
        var card = await Open("DEC-1");
        await card.Move.Run();
        var sheet = Assert.IsType<BoardMenuSheet>(_tab.Sheet);
        Assert.Equal(("Move to", "To Do"), (sheet.Title, Assert.Single(sheet.Rows).Label));

        await sheet.Rows[0].Open.Run();

        Assert.Null(_tab.Sheet);
        Assert.Contains(_sindri.Calls, static c => c.StartsWith("POST", StringComparison.Ordinal) && c.Contains("move", StringComparison.Ordinal));
    }

    private IEnumerable<string> Sent => _sindri.Calls.Where(static c => c.StartsWith("POST", StringComparison.Ordinal));

    private static Uri Address() => RemoteSindri.Address(5000);

    private async Task<PhoneBoardCard> Open(params string[] decisions)
    {
        Waits.Decisions(_sindri, risky: true, decisions);
        var named = string.Join(',', decisions.Select(static d => $"\"{d}\""));
        _sindri.On(
            "GET /sindri/boards/brd_1",
            $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"In Progress","title":"Fix the thing","version":1},"decisions":[{{{named}}}]}],"prOnly":[],"leftBehind":0}}""");
        await _door.Tab!.Load();
        await _tab.Load();
        _tab.Panes.Pick("card_1");
        await _tab.Reading;
        return Assert.Single(_tab.Cards);
    }
}
