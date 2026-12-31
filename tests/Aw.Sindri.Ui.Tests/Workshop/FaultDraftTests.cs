using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Issue 7120: a changed text stays until it is sent or taken back, one press is one message, and the picture can be seen large.</summary>
[Lane(TestLane.Unit)]
public sealed class FaultDraftTests
{
    private const string Mine = "My own words";

    private readonly FakeSindriApi _server = new();
    private readonly FakeMarkablePage _page = new() { Shows = PagePictures.Of(ground: 255, others: 900, other: 20) };
    private readonly FaultMarkViewModel _marking;

    public FaultDraftTests()
    {
        _server.SeedBoards(BoardSamples.Board([new BoardCardView(new BoardCardRowView("crd_1", "To Do", "Checkout is slow"))], [], leftBehind: 0, BoardSamples.Github));
        _marking = new FaultMarkViewModel(_server, static () => new Uri("http://127.0.0.1:7410/"), () => _page, new FakeTimeProvider());
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_click_on_another_part_keeps_a_changed_text_and_says_how_to_go_on()
    {
        await MarkPart();
        var made = _marking.Details;
        _marking.Details = Mine;

        Assert.False(await _marking.Mark(0.9, 0.9, Token));
        Assert.Equal((Mine, true, Labels.FaultTextKept), (_marking.Details, _marking.IsTextChanged, _marking.Problem));

        _marking.UndoText();
        Assert.Equal((made, false, string.Empty), (_marking.Details, _marking.IsTextChanged, _marking.Problem));
        Assert.True(await _marking.Mark(0.9, 0.9, Token));
    }

    [Fact]
    public async Task A_text_changed_while_the_page_answers_a_click_stays()
    {
        await MarkPart();
        var late = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _page.Answer = () => late.Task;
        var marked = _marking.Mark(0.9, 0.9, Token);
        _marking.Details = Mine;

        late.SetResult(PartAnswers.PayButton);

        Assert.False(await marked);
        Assert.Equal(Mine, _marking.Details);
    }

    [Fact]
    public async Task After_a_failed_send_and_Stop_the_changed_text_comes_back_with_its_part_and_picture()
    {
        await MarkPart();
        (_marking.Sentence, _marking.Details) = ("Broken", Mine);
        _marking.TogglePicture();
        _server.DetailsError = new Error("SND-X", ErrorKind.Unavailable, "busy");
        await _marking.Send(start: false, Token);
        _marking.Stop();
        Assert.False(_marking.HasPart);
        _server.DetailsError = null;

        await _marking.Start(Token);

        Assert.Equal((true, Mine, true, false, true), (_marking.HasPart, _marking.Details, _marking.HasPicture, _marking.SendsPicture, _marking.IsTextChanged));
        await _marking.Send(start: false, Token);
        Assert.Equal(Mine, _server.DetailSaves[^1].Notes);
        Assert.Equal(_server.AddedCards[0].LocalKey, _server.AddedCards[1].LocalKey);
    }

    [Fact]
    public async Task What_was_sent_or_never_changed_does_not_come_back()
    {
        await MarkPart();
        (_marking.Sentence, _marking.Details) = ("Broken", Mine);
        await _marking.Send(start: false, Token);
        await _marking.Start(Token);
        Assert.False(_marking.HasPart);

        Assert.True(await _marking.Mark(0.3, 0.52, Token));
        _marking.Stop();
        await _marking.Start(Token);

        Assert.False(_marking.HasPart);
    }

    [Fact]
    public async Task Two_quick_presses_tell_the_agent_once()
    {
        await MarkPart();
        _marking.Target = _marking.Targets[1];
        _marking.Sentence = "Broken";
        var late = new TaskCompletionSource<Result<CardWakeResult>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.Wake = _ => late.Task;

        var first = _marking.Send(start: true, Token);
        var second = _marking.Send(start: true, Token);
        late.SetResult(new CardWakeResult(Outcome: "delivered"));
        await Task.WhenAll(first, second);

        _ = Assert.Single(_server.Woken);
        _ = Assert.Single(_server.KeptPictures);
    }

    [Fact]
    public async Task The_picture_is_seen_large_until_Esc_or_until_it_is_left_out()
    {
        await MarkPart();
        _marking.ToggleLarge();
        Assert.Equal((true, Labels.FaultPictureSmall), (_marking.ShowsLarge, _marking.LargeLabel));

        _marking.Leave();
        Assert.Equal((false, true), (_marking.ShowsLarge, _marking.IsMarking));

        _marking.ToggleLarge();
        _marking.TogglePicture();
        Assert.False(_marking.ShowsLarge);
        _marking.ToggleLarge();
        Assert.False(_marking.ShowsLarge);

        _marking.Leave();
        Assert.False(_marking.IsMarking);
    }

    [Fact]
    public async Task The_card_of_a_sent_fault_opens_on_its_board()
    {
        (string Board, string Card)? opened = null;
        var marking = new FaultMarkViewModel(_server, static () => new Uri("http://127.0.0.1:7410/"), () => _page, new FakeTimeProvider()) { OpenCard = (board, card) => opened = (board, card) };
        await marking.Start(Token);
        Assert.True(await marking.Mark(0.3, 0.52, Token));
        marking.Sentence = "Broken";
        await marking.Send(start: false, Token);
        Assert.True(marking.IsOpen);

        marking.OpenSentCard();
        marking.Dismiss();

        Assert.Equal((Assert.Single(marking.Boards).Id, "crd_new_1"), opened);
        Assert.False(marking.IsOpen);
    }

    private async Task MarkPart()
    {
        await _marking.Start(Token);
        Assert.True(await _marking.Mark(0.3, 0.52, Token));
    }
}
