using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The kind and the column names in "+ Add board" (issue 6105): what is sent to make the board, and which columns get a skill.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardAddKindTests
{
    private const string BugColumns = "Backlog,Fix,Review,Address review,Ship,PR champion,Ready to merge,Done";
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<BoardHubViewModel> Form()
    {
        var row = new BoardRowView("brd_1", "Manual", ["To Do", "In Progress", "Drafts", "In Review", "Done"]);
        _server.SeedBoards(new ComposedBoardView(row, [], [], LeftBehind: 0));
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()));
        await hub.Refresh(_api, Token);
        hub.BeginAddBoard();
        hub.NewBoardName = "Mobile";
        return hub;
    }

    private List<string> Calls(string start) => [.. _server.BoardCallLog.Where(c => c.StartsWith(start, StringComparison.Ordinal))];

    [Fact]
    public async Task A_bug_board_gets_its_columns_and_their_skills()
    {
        var hub = await Form();
        hub.SelectedBoardKind = BoardKindChoice.Bugs;

        await hub.SubmitAddBoard(Token);

        Assert.Equal(["create-board Mobile|" + BugColumns], Calls("create-board"));
        Assert.Equal(
            [
                "save-binding brd_new_1|Fix|enter|/bugFixOrchestrator:ticket",
                "save-binding brd_new_1|Review|enter|/review:pull",
                "save-binding brd_new_1|Address review|enter|/addressReview:pull",
                "save-binding brd_new_1|Ship|enter|/shipRelease:none",
                "save-binding brd_new_1|PR champion|enter|/prChampion:pull",
            ],
            Calls("save-binding"));
        Assert.Equal(BugColumns.Split(','), hub.Columns.Select(static c => c.Key), StringComparer.Ordinal);
        Assert.Equal(new ColumnSkillView("shipRelease", "none", Args: "--no-deploy --no-champion --skip-docs"), BoardKindChoice.Bugs.Skills[3].Skill);
        Assert.Equal((false, string.Empty), (hub.IsAddingBoard, hub.AddBoardNote));
    }

    [Fact]
    public async Task A_planned_work_board_builds_from_the_cards_spec()
    {
        var hub = await Form();
        hub.SelectedBoardKind = BoardKindChoice.Planned;

        await hub.SubmitAddBoard(Token);

        Assert.Equal(["create-board Mobile|" + BugColumns.Replace("Fix", "Build", StringComparison.Ordinal)], Calls("create-board"));
        Assert.Equal("save-binding brd_new_1|Build|enter|/specToProvenPR:path", Calls("save-binding")[0]);
        Assert.Equal(5, Calls("save-binding").Count);
        Assert.Equal(new ColumnSkillView("specToProvenPR", "path", "spec"), BoardKindChoice.Planned.Skills[0].Skill);
        Assert.Equal(new ColumnSkillView("shipRelease", "none", Args: "--no-deploy --no-champion --skip-docs"), BoardKindChoice.Planned.Skills[3].Skill);
    }

    [Fact]
    public async Task A_standard_board_sends_no_columns_and_sets_no_skill()
    {
        var hub = await Form();

        await hub.SubmitAddBoard(Token);

        Assert.Equal(["create-board Mobile"], Calls("create-board"));
        Assert.Empty(Calls("save-binding"));
    }

    [Fact]
    public async Task Typed_columns_make_a_board_with_those_columns()
    {
        var hub = await Form();
        hub.NewBoardColumns = " Ideas, Doing ,Done";

        await hub.SubmitAddBoard(Token);

        Assert.Equal(["create-board Mobile|Ideas,Doing,Done"], Calls("create-board"));
        Assert.Empty(Calls("save-binding"));
    }

    [Fact]
    public async Task A_kind_fills_in_its_columns_and_a_column_taken_out_takes_its_skill_along()
    {
        var hub = await Form();
        hub.SelectedBoardKind = BoardKindChoice.Bugs;
        Assert.Equal(BugColumns.Replace(",", ", ", StringComparison.Ordinal), hub.NewBoardColumns);
        Assert.Contains("Ship /shipRelease", hub.NewBoardRuns, StringComparison.Ordinal);

        hub.NewBoardColumns = "Backlog, fix, Review, Done";

        Assert.Equal("A card moved into a column runs its skill: fix /bugFixOrchestrator, Review /review.", hub.NewBoardRuns);
        await hub.SubmitAddBoard(Token);
        Assert.Equal(["save-binding brd_new_1|fix|enter|/bugFixOrchestrator:ticket", "save-binding brd_new_1|Review|enter|/review:pull"], Calls("save-binding"));
    }

    [Fact]
    public async Task An_emptied_list_of_columns_makes_the_default_columns_with_no_skill()
    {
        var hub = await Form();
        hub.SelectedBoardKind = BoardKindChoice.Bugs;
        hub.NewBoardColumns = " ";

        await hub.SubmitAddBoard(Token);

        Assert.Equal(string.Empty, hub.NewBoardRuns);
        Assert.Equal(["create-board Mobile"], Calls("create-board"));
        Assert.Empty(Calls("save-binding"));
    }

    [Fact]
    public async Task A_skill_that_cant_be_set_is_named_and_the_others_are_still_set()
    {
        var hub = await Form();
        hub.SelectedBoardKind = BoardKindChoice.Bugs;
        _server.RefusedBindings["Fix"] = new Error("SND-API-INVALID", ErrorKind.Invalid, "Claude Code loads no skill 'bugFixOrchestrator'");

        await hub.SubmitAddBoard(Token);
        await hub.Refresh(_api, Token);

        Assert.StartsWith("The board is made, but no skill was set for Fix. ", hub.AddBoardNote, StringComparison.Ordinal);
        Assert.Equal(5, Calls("save-binding").Count);
        Assert.Equal((false, "Mobile"), (hub.IsAddingBoard, hub.BoardName));

        hub.BeginAddBoard();
        Assert.Equal(string.Empty, hub.AddBoardNote);

        // Switching to another board also clears a stale partial-save note
        hub.SelectedBoardKind = BoardKindChoice.Bugs;
        hub.NewBoardName = "Web";
        await hub.SubmitAddBoard(Token);
        Assert.StartsWith("The board is made, but no skill was set for Fix. ", hub.AddBoardNote, StringComparison.Ordinal);
        await hub.Pick("brd_1", Token);
        Assert.Equal(string.Empty, hub.AddBoardNote);
    }

    [Fact]
    public async Task The_form_starts_over_when_it_closes()
    {
        var hub = await Form();
        hub.SelectedBoardKind = BoardKindChoice.Bugs;

        hub.CancelAddBoard();

        Assert.Equal((BoardKindChoice.Standard, string.Empty), (hub.SelectedBoardKind, hub.NewBoardColumns));
    }
}
