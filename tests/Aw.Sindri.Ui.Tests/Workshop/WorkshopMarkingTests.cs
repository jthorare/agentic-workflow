using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Marking a fault on the page of the Workshop (issue 7048): when it can start, and that the page's going away ends it with one line.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkshopMarkingTests
{
    private const string Home = "http://localhost:5173/";

    private readonly FakeWebEngine _engine = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly FakeSindriApi _server = new();
    private readonly WorkshopPageViewModel _workshop;
    private readonly FaultMarkViewModel _marking;

    public WorkshopMarkingTests()
    {
        _server.SeedBoards(BoardSamples.Board([], [], leftBehind: 0, BoardSamples.Github));
        IMarkablePage? Now() => _workshop?.Page as IMarkablePage;
        _marking = new FaultMarkViewModel(_server, static () => new Uri("http://127.0.0.1:7410/"), Now, _clock);
        _workshop = new WorkshopPageViewModel(_engine, _clock) { Marking = _marking };
        _workshop.SetShown(shown: true);
        _workshop.AddressText = "localhost:5173";
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void A_page_can_be_marked_once_it_is_there()
    {
        List<string?> told = [];
        _workshop.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        Assert.False(_workshop.CanMark);
        _workshop.Open();
        _engine.Last.Say(WebPageStep.Started, Home);
        Assert.False(_workshop.CanMark);
        _workshop.Mark();
        Assert.False(_marking.IsMarking);

        _engine.Last.Say(WebPageStep.Arrived, Home);
        Assert.True(_workshop.CanMark);
        told.Clear();
        _workshop.Mark();

        Assert.True(_marking.IsMarking);
        Assert.Contains(nameof(WorkshopPageViewModel.CanMark), told, StringComparer.Ordinal);
        Assert.False(_workshop.CanMark);
    }

    [Theory]
    [InlineData("reload", Labels.FaultPageWent)]
    [InlineData("back", Labels.FaultPageWent)]
    [InlineData("forward", Labels.FaultPageWent)]
    [InlineData("another address", Labels.FaultPageWent)]
    [InlineData("a link of its own", Labels.FaultPageWent)]
    [InlineData("failed", Labels.FaultPageClosed)]
    [InlineData("crashed", Labels.FaultPageClosed)]
    [InlineData("left", Labels.FaultPageClosed)]
    [InlineData("quit", Labels.FaultPageClosed)]
    public async Task The_page_going_away_ends_the_marking_with_one_line(string how, string line)
    {
        await MarkPart();
        _marking.Sentence = "Half a sen";

        Go(how);

        Assert.Equal((false, false, line, true, "Half a sen"), (_marking.IsMarking, _marking.HasPart, _marking.Problem, _marking.IsOpen, _marking.Sentence));
    }

    [Fact]
    public async Task A_page_that_goes_while_it_is_asked_marks_nothing()
    {
        Open();
        _workshop.Mark();
        _engine.Last.Answer = PartAnswers.PayButton;
        var late = new TaskCompletionSource<PagePicture?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _engine.Last.Takes = late.Task;
        var marked = _marking.Mark(0.3, 0.5, Token);

        _workshop.SetShown(shown: false);
        late.SetResult(PagePictures.Of(ground: 255, others: 900, other: 20));

        Assert.False(await marked);
        Assert.False(_marking.HasPart);
    }

    [Fact]
    public async Task The_rest_of_the_same_page_arriving_does_not_end_it()
    {
        await MarkPart();

        _engine.Last.Say(WebPageStep.Finished, Home);

        Assert.True(_marking.HasPart);
    }

    private void Go(string how)
    {
        switch (how)
        {
            case "reload": _workshop.Reload(); break;
            case "back": _workshop.Back(); break;
            case "forward": _workshop.Forward(); break;
            case "another address": _workshop.Open(); break;
            case "a link of its own": _engine.Last.Say(WebPageStep.Started, Home + "next"); break;
            case "failed": _engine.Last.Say(WebPageStep.Failed, Home); break;
            case "crashed": _engine.Last.Say(WebPageStep.Crashed); break;
            case "left": _workshop.SetShown(shown: false); break;
            default: _ = _workshop.Close(); break;
        }
    }

    private void Open()
    {
        _workshop.Open();
        _engine.Last.Say(WebPageStep.Started, Home);
        _engine.Last.Say(WebPageStep.Arrived, Home);
    }

    private async Task MarkPart()
    {
        Open();
        _workshop.Mark();
        _engine.Last.Answer = PartAnswers.PayButton;
        Assert.True(await _marking.Mark(0.3, 0.5, Token));
    }
}
