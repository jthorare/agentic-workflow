using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Workshop;
using Aw.Sindri.Ui.Api.Worktrees;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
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

    [Fact]
    public Task Try_it_from_a_card_defaults_fault_marking_to_that_cards_board_and_follows_a_new_target() => UiThread.Run(async () =>
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        try
        {
            var (shell, engine) = await ConnectTwoBoardShell(stop.Token);
            var marking = Assert.IsType<FaultMarkViewModel>(shell.Workshop.Marking);

            await TryCardOnBoard(shell, engine, "brd_2", "crd_2");
            await marking.Start(Token);
            Assert.Equal("brd_2", marking.Board?.Id);

            marking.Stop();
            await TryCardOnBoard(shell, engine, "brd_1", "crd_1");
            await marking.Start(Token);
            Assert.Equal("brd_1", marking.Board?.Id);
        }
        finally
        {
            await stop.CancelAsync();
        }
    }, Token);

    [Fact]
    public Task Explicit_board_choice_stays_when_fault_marking_reopens_on_the_same_flow() => UiThread.Run(async () =>
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        try
        {
            var (shell, engine) = await ConnectTwoBoardShell(stop.Token);
            var marking = Assert.IsType<FaultMarkViewModel>(shell.Workshop.Marking);

            await TryCardOnBoard(shell, engine, "brd_2", "crd_2");
            await marking.Start(Token);
            Assert.Equal("brd_2", marking.Board?.Id);

            marking.Board = marking.Boards.Single(static b => string.Equals(b.Id, "brd_1", StringComparison.Ordinal));
            marking.Stop();
            await marking.Start(Token);

            Assert.Equal("brd_1", marking.Board?.Id);
        }
        finally
        {
            await stop.CancelAsync();
        }
    }, Token);

    [Fact]
    public async Task Missing_preferred_board_falls_back_to_first_board()
    {
        _server.SeedBoards(
            BoardSamples.Board([], [], leftBehind: 0, BoardSamples.Github),
            new ComposedBoardView(new BoardRowView("brd_2", "Design", ["Backlog", "Done"], "acme/design"), [], [], 0, BoardSamples.Github));
        _marking.PreferBoard("brd_missing");

        await _marking.Start(Token);

        Assert.Equal("brd_1", _marking.Board?.Id);
    }

    [Fact]
    public async Task Preferring_a_board_after_boards_are_loaded_switches_immediately_and_reloads_targets()
    {
        var card1 = BoardSamples.Card("crd_1", "In Progress", "App task");
        var card2 = BoardSamples.Card("crd_2", "In Progress", "Design task");
        _server.SeedBoards(
            BoardSamples.Board([card1], [], leftBehind: 0, BoardSamples.Github),
            new ComposedBoardView(new BoardRowView("brd_2", "Design", ["Backlog", "In Progress", "Done"], "acme/design"), [card2], [], 0, BoardSamples.Github));

        await _marking.Start(Token);
        Assert.Equal("brd_1", _marking.Board?.Id);

        _marking.PreferBoard("brd_2");

        Assert.Equal("brd_2", _marking.Board?.Id);
        await WaitUntil(() => _marking.Targets.Any(static t => string.Equals(t.Card, "crd_2", StringComparison.Ordinal)));

        _marking.PreferBoard("brd_1");

        Assert.Equal("brd_1", _marking.Board?.Id);
        await WaitUntil(() => _marking.Targets.Any(static t => string.Equals(t.Card, "crd_1", StringComparison.Ordinal)));

        _marking.Stop();
        await _marking.Start(Token);
        Assert.Equal("brd_1", _marking.Board?.Id);
    }

    private static async Task<(ShellViewModel Shell, FakeWebEngine Engine)> ConnectTwoBoardShell(CancellationToken stopToken)
    {
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var engine = new FakeWebEngine();
        var server = CreateTwoBoardServer();
        var shell = new ShellViewModel(records, server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard(), window: WindowPorts.None with { Web = engine });
        await shell.Restore(Token);
        _ = shell.Run(stopToken);
        await WaitUntil(() => shell.Health.ApiUrl() is not null);
        Assert.True(shell.OpenBoard());
        await shell.Board.Refresh(Assert.IsType<Uri>(shell.Health.ApiUrl()), Token);
        return (shell, engine);
    }

    private static FakeSindriApi CreateTwoBoardServer()
    {
        var server = new FakeSindriApi
        {
            Catalog = RouteAnswer.Api("commands", "catalog"),
            NeedsYouView = RouteAnswer.Api("needs-you", "empty"),
            RemoteAnswer = new RouteAnswer(HttpStatusCode.OK, """{"enabled":true,"listening":true,"closedReason":null,"remotePort":7423,"tunnel":"","devices":[]}"""),
            WorkshopRuns =
            [
                new WorkshopRunView("r1", "app", "/work/wt-1", "ready", Detail: null, Home, A.Noon, EndedAt: null, []),
                new WorkshopRunView("r2", "design", "/work/wt-2", "ready", Detail: null, Home, A.Noon, EndedAt: null, []),
            ],
        };
        server.SeedWorktrees(
            new WorktreeView("wt_1", "/work/wt-1", "app", "feat/app", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: false, "human"),
            new WorktreeView("wt_2", "/work/wt-2", "design", "feat/design", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: false, "human"));
        var card1 = BoardSamples.Card("crd_1", "In Progress", "App checkout") with { Worktrees = ["wt_1"] };
        var card2 = BoardSamples.Card("crd_2", "In Progress", "Design tokens") with { Worktrees = ["wt_2"] };
        server.SeedBoards(
            BoardSamples.Board([card1], [], leftBehind: 0, BoardSamples.Github),
            new ComposedBoardView(new BoardRowView("brd_2", "Design", ["Backlog", "In Progress", "Done"], "acme/design"), [card2], [], 0, BoardSamples.Github));
        return server;
    }

    private static async Task TryCardOnBoard(ShellViewModel shell, FakeWebEngine engine, string boardId, string cardId)
    {
        Assert.True(shell.OpenBoard());
        await shell.Board.Pick(boardId, Token);
        Assert.Equal(boardId, shell.Board.CurrentBoardId());
        var card = shell.Board.Columns.SelectMany(static c => c.Cards).Single(c => string.Equals(c.Id, cardId, StringComparison.Ordinal));
        var pagesBefore = engine.Pages.Count;
        Assert.NotNull(shell.Board.OpenTryIt);
        shell.Board.OpenTryIt(card);
        await WaitUntil(() => shell.Workshop.TryIt is { Stage: TryStage.Live } && engine.Pages.Count > pagesBefore);
        engine.Last.Say(WebPageStep.Started, Home);
        engine.Last.Say(WebPageStep.Arrived, Home);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.True(condition());
    }
}
