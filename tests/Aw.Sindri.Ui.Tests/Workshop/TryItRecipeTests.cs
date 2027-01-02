using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Workshop;
using Aw.Sindri.Contracts.Worktrees;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Issue 6114: an agent writes or repairs the workshop file, from "Try it" (4-step setup guide).</summary>
[Lane(TestLane.Unit)]
public sealed class TryItRecipeTests
{
    private const string Tree = "/work/wt";
    private const string SetupTitle = "Set up how demo-app starts";
    private const string Page = "http://127.0.0.1:5173/";

    private readonly FakeSindriApi _api = new();
    private readonly List<(string Board, string Card)> _opened = [];

    private TryItViewModel Trying(string? boardRepo = "demo-app")
    {
        _api.SeedWorktrees(new WorktreeView("wt_1", Tree, "demo-app", "b", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: false, "human"));
        Seed(boardRepo, []);
        return new TryItViewModel(_api, static () => new Uri("http://127.0.0.1:7410/"), new FakeTimeProvider(A.Noon))
        {
            OpenCard = (b, c) => _opened.Add((b, c)),
        };
    }

    private static string SetupId(int number) => SetupCards.Id(BoardSamples.Row.Id, SetupCards.Key("demo-app", number));

    private void Seed(string? boardRepo, BoardCardView[] cards)
    {
        var board = BoardSamples.Board(cards, [], leftBehind: 0, BoardSamples.Github);
        _api.SeedBoards(board with { Board = board.Board with { Repo = boardRepo } });
    }

    private async Task<TryItViewModel> WithoutAFile(string? boardRepo = "demo-app", string title = "Fix the list")
    {
        var trying = Trying(boardRepo);
        _api.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file");
        await trying.Open(new TryTarget("c1", title, ["wt_1"]));
        return trying;
    }

    [Fact]
    public async Task A_repo_without_the_file_offers_an_agent_and_shows_step_one_of_four()
    {
        var trying = await WithoutAFile();

        Assert.True(trying.CanAskAgent);
        Assert.Equal(4, trying.Guide.Count);
        Assert.Equal("1 Ask an agent", Assert.Single(trying.Guide, static s => s.Current).Text);
        Assert.Empty(_api.AddedCards);
    }

    [Fact]
    public async Task Asking_makes_one_card_with_four_step_guide_and_starts_its_agent()
    {
        var trying = await WithoutAFile();

        await trying.AskAgent();

        var card = Assert.Single(_api.AddedCards);
        Assert.Equal((SetupTitle, "workshop-setup:demo-app"), (card.Title, card.LocalKey));
        var notes = Assert.Single(_api.DetailSaves).Notes;
        Assert.Contains("1. Discover", notes, StringComparison.Ordinal);
        Assert.Contains("2. Draft", notes, StringComparison.Ordinal);
        Assert.Contains("3. Verify", notes, StringComparison.Ordinal);
        Assert.Contains("4. Save", notes, StringComparison.Ordinal);
        Assert.Contains("`sindri workshop draft`", notes, StringComparison.Ordinal);
        Assert.Contains("`sindri workshop show`", notes, StringComparison.Ordinal);
        Assert.Contains("don't run `sindri workshop approve`", notes, StringComparison.Ordinal);
        Assert.Contains("`.agentic-workflow/workshop.json`", notes, StringComparison.Ordinal);
        var wake = Assert.Single(_api.Woken);
        Assert.Equal((string.Empty, "owner"), (wake.Text, wake.Source));
        Assert.Equal((TryStage.Asked, "2 It writes the steps"), (trying.Stage, Assert.Single(trying.Guide, static s => s.Current).Text));
        trying.OpenSetupCard();
        Assert.Equal(wake.Card, Assert.Single(_opened).Card);
    }

    [Fact]
    public async Task Double_click_on_setup_never_sends_duplicate_messages_or_cards()
    {
        var trying = await WithoutAFile();
        var gate = new TaskCompletionSource<Result<CardWakeResult>>();
        _api.Wake = _ => gate.Task;

        var first = trying.AskAgent();
        var second = trying.AskAgent();
        Assert.True(trying.IsBusy);
        gate.SetResult(new CardWakeResult(_api.Woken[0].RequestId, "started"));
        await Task.WhenAll(first, second);

        _ = Assert.Single(_api.AddedCards);
        _ = Assert.Single(_api.Woken);
        Assert.Equal(TryStage.Asked, trying.Stage);
    }

    [Fact]
    public async Task Setup_card_started_elsewhere_meanwhile_does_not_wake_again()
    {
        var trying = await WithoutAFile();
        Seed("demo-app", [new BoardCardView(new BoardCardRowView(SetupId(1), "To Do", SetupTitle), HadAgent: true)]);

        await trying.AskAgent();

        Assert.Empty(_api.AddedCards);
        Assert.Empty(_api.Woken);
        Assert.Equal(TryStage.Asked, trying.Stage);
        trying.OpenSetupCard();
        Assert.Equal(SetupId(1), Assert.Single(_opened).Card);
    }

    [Fact]
    public async Task Without_a_board_for_the_repo_nothing_is_made_and_it_says_what_to_do()
    {
        var trying = await WithoutAFile(boardRepo: "other");

        await trying.AskAgent();

        Assert.Equal((TryStage.NoFile, "No board has this repo. Make one on Work first."), (trying.Stage, trying.Note));
        Assert.Empty(_api.AddedCards);
        Assert.Empty(_api.Woken);
    }

    [Fact]
    public async Task An_agent_that_does_not_start_leaves_the_button_to_press_again()
    {
        var trying = await WithoutAFile();
        _api.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-001", ErrorKind.Unavailable, "no agent fits"));

        await trying.AskAgent();

        Assert.Equal((TryStage.NoFile, true, false), (trying.Stage, trying.CanAskAgent, trying.IsBusy));
        Assert.Contains("already has an agent", trying.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void The_id_of_a_setup_card_is_the_one_Sindri_gives_its_key() =>
        Assert.Equal("crd_002fe5d15920abdf0c25a6245e6458db", SetupCards.Id("brd_1", "workshop-setup:demo"));

    [Theory]
    [InlineData(true, 4)]
    [InlineData(false, 0)]
    public async Task The_guide_goes_on_only_on_the_setup_card(bool setup, int steps)
    {
        var trying = Trying();
        _api.Workshop = new WorkshopView("demo-app", Tree, "h1", Approved: false, Approval: null, Commit: null, Doubt: null, [new WorkshopStepView("web", "server", ["npm"], Dir: null, Ready: "/", Settings: null, Open: true)], [], Previous: null);

        await trying.Open(new TryTarget(setup ? SetupId(1) : "c1", "Renamed by a person", ["wt_1"]));

        Assert.Equal((TryStage.Ask, steps), (trying.Stage, trying.Guide.Count));
    }

    [Fact]
    public async Task A_setup_card_whose_app_runs_says_what_is_left()
    {
        var trying = Trying();
        _api.WorkshopRuns = [new WorkshopRunView("r1", "demo-app", Tree, "ready", Detail: null, Page, A.Noon, EndedAt: null, [])];

        var going = trying.Open(new TryTarget(SetupId(1), SetupTitle, ["wt_1"]));

        Assert.Equal("It works. Merge this card's pull request, and every new card of demo-app can use it.", trying.Left);
        trying.Leave();
        await going;
        Assert.Empty(trying.Left);
    }

    [Fact]
    public async Task Another_card_of_the_repo_sends_the_person_to_the_setup_card_that_has_an_agent()
    {
        var trying = Trying();
        Seed("demo-app", [new BoardCardView(new BoardCardRowView(SetupId(1), "To Do", "Renamed by a person"), HadAgent: true)]);
        _api.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file");

        await trying.Open(new TryTarget("c1", "Fix the list", ["wt_1"]));

        Assert.Equal((TryStage.Asked, "An agent is setting this up", false, true), (trying.Stage, trying.Heading, trying.CanAskAgent, trying.CanOpenSetupCard));
        trying.OpenSetupCard();
        Assert.Equal(SetupId(1), Assert.Single(_opened).Card);
    }

    [Fact]
    public async Task An_open_setup_card_without_an_agent_is_started_and_not_made_again()
    {
        var trying = Trying();
        Seed("demo-app", [new BoardCardView(new BoardCardRowView(SetupId(1), "To Do", "Renamed by a person"))]);
        _api.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file");
        await trying.Open(new TryTarget("c1", "Fix the list", ["wt_1"]));

        await trying.AskAgent();

        Assert.Empty(_api.AddedCards);
        Assert.Equal(SetupId(1), Assert.Single(_api.Woken).Card);
    }

    [Fact]
    public async Task A_setup_card_that_is_done_gives_way_to_a_new_one()
    {
        var trying = Trying();
        Seed("demo-app", [new BoardCardView(new BoardCardRowView(SetupId(1), "Done", SetupTitle), HadAgent: true)]);
        _api.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file");
        await trying.Open(new TryTarget("c1", "Fix the list", ["wt_1"]));
        Assert.Equal(TryStage.NoFile, trying.Stage);

        await trying.AskAgent();

        Assert.Equal("workshop-setup:demo-app:2", Assert.Single(_api.AddedCards).LocalKey);
    }

    [Fact]
    public async Task A_lost_answer_is_asked_again_with_the_same_request()
    {
        var trying = await WithoutAFile();
        Seed("demo-app", [new BoardCardView(new BoardCardRowView(SetupId(1), "To Do", SetupTitle))]);
        _api.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(SindriUiErrors.Unreachable.With("no answer"));
        await trying.AskAgent();
        Assert.Contains("may have started", trying.Note, StringComparison.Ordinal);
        _api.Wake = null;

        await trying.AskAgent();

        Assert.Equal(2, _api.Woken.Count);
        Assert.Equal(_api.Woken[0].RequestId, _api.Woken[1].RequestId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("other")]
    public async Task Originating_board_with_missing_or_other_repo_falls_back_to_repo_board(string? originRepo)
    {
        var trying = Trying();
        var repoBoard = BoardSamples.Board([], [], leftBehind: 0, BoardSamples.Github);
        _api.SeedBoards(
            new ComposedBoardView(new BoardRowView("brd_origin", "Chores", ["Backlog", "Done"], originRepo), [], [], 0, BoardSamples.Github),
            repoBoard with { Board = repoBoard.Board with { Id = "brd_repo", Repo = "demo-app" } });
        _api.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file");

        await trying.Open(new TryTarget("c1", "Fix the list", ["wt_1"], BoardId: "brd_origin"));
        await trying.AskAgent();

        var card = Assert.Single(_api.AddedCards);
        Assert.Equal("brd_repo", card.Board);
        Assert.Equal(TryStage.Asked, trying.Stage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("other")]
    public async Task Originating_board_with_missing_or_other_repo_and_no_matching_board_makes_nothing(string? originRepo)
    {
        var trying = Trying();
        _api.SeedBoards(new ComposedBoardView(new BoardRowView("brd_origin", "Chores", ["Backlog", "Done"], originRepo), [], [], 0, BoardSamples.Github));
        _api.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file");

        await trying.Open(new TryTarget("c1", "Fix the list", ["wt_1"], BoardId: "brd_origin"));
        await trying.AskAgent();

        Assert.Equal((TryStage.NoFile, "No board has this repo. Make one on Work first."), (trying.Stage, trying.Note));
        Assert.Empty(_api.AddedCards);
        Assert.Empty(_api.Woken);
    }

    [Fact]
    public async Task Originating_board_with_null_repo_still_finds_running_setup_card_on_repo_board()
    {
        var trying = Trying();
        var setupId = SetupCards.Id("brd_repo", SetupCards.Key("demo-app", 1));
        var repoBoard = BoardSamples.Board([new BoardCardView(new BoardCardRowView(setupId, "To Do", SetupTitle), HadAgent: true)], [], leftBehind: 0, BoardSamples.Github);
        _api.SeedBoards(
            new ComposedBoardView(new BoardRowView("brd_origin", "Chores", ["Backlog", "Done"], Repo: null), [], [], 0, BoardSamples.Github),
            repoBoard with { Board = repoBoard.Board with { Id = "brd_repo", Repo = "demo-app" } });
        _api.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file");

        await trying.Open(new TryTarget("c1", "Fix the list", ["wt_1"], BoardId: "brd_origin"));

        Assert.Equal((TryStage.Asked, true), (trying.Stage, trying.CanOpenSetupCard));
        trying.OpenSetupCard();
        Assert.Equal(("brd_repo", setupId), Assert.Single(_opened));
    }
}
