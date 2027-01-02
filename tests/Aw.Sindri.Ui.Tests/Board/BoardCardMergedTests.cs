using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 7012: the main button of a card whose pull request is merged moves it to the finished column, and never back to work.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardMergedTests
{
    private static readonly string[] _columns = ["Backlog", "To Do", "In Progress", "Drafts", "In Review", "Done"];
    private static readonly string[] _unfinished = ["Backlog", "To Do", "In Progress", "Drafts", "In Review"];

    private static readonly CardSeatRefusalView _refused = new("SND-WAKE-008", "An earlier message to this card may not have arrived.", "Release it first.");

    private readonly List<string> _moves = [];
    private readonly List<string> _starts = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BoardCardPorts Ports => new(
        (_, _) => Task.FromResult<Error?>(null),
        new FakeLauncher().OpenUri,
        StartCard: (card, _, _) =>
        {
            _starts.Add(card.Id);
            return Task.FromResult<Error?>(null);
        },
        MoveCard: (card, column, _) =>
        {
            _moves.Add(column);
            card.ApplyColumn(column);
            return Task.FromResult<Error?>(null);
        });

    private static BoardCardView Merged(string column, int sessions = 0)
    {
        var card = BoardSamples.Card("crd_1", column, "Rate limit the export", sessions: sessions, working: 0);
        return card with { Card = card.Card with { PrimaryPr = "acme/app#42" }, PrMerged = true };
    }

    // a card with no agent whose pull request merged (true) or closed without a merge (false), or that has none (null)
    private static BoardCardView Ending(string column, bool? merged)
    {
        var card = BoardSamples.Card("crd_1", column, "Rate limit the export", sessions: 0, working: 0);
        return merged is null ? card : card with { Card = card.Card with { PrimaryPr = "acme/app#42" }, PrMerged = merged };
    }

    private static BoardCardView OpenPull(string column) =>
        BoardSamples.Card("crd_1", column, "Rate limit the export", BoardSamples.Pr(42), sessions: 0, working: 0) with { AgentEnded = true };

    private static BoardBindingRowView Bound(string column) => new(
        "bnd_1", "brd_1", column, "enter", ActionName: null, Filter: null, "build-it", WorkflowRevision: 1, SpecHash: "sha256:test", Repo: "acme/app",
        InputMap: null, OutcomeDestination: null, Paused: false, Disabled: false, Revision: 1, UpdatedAt: BoardSamples.Noon);

    private BoardCardViewModel Card(BoardCardView served, string[]? columns = null, bool bound = false)
    {
        var card = new BoardCardViewModel(served, Ports);
        var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { BoardCardQuickActionResolver.DraftsDefaultWorkflow, BoardCardQuickActionResolver.InReviewDefaultWorkflow };
        card.SetQuickActionContext(new BoardCardQuickActionContext(columns ?? _columns, bound ? [Bound(served.Card.Column)] : [], active));
        return card;
    }

    private static string[] MovesInMenu(BoardCardViewModel card) =>
        [.. card.QuickActionMenuItems.Where(static a => a.Kind == BoardCardQuickActionKind.MoveToColumn).Select(static a => a.Label)];

    [Theory]
    [InlineData("Backlog")]
    [InlineData("To Do")]
    [InlineData("In Progress")]
    [InlineData("Drafts")]
    [InlineData("In Review")]
    public async Task A_merged_card_moves_to_done_with_one_press(string column)
    {
        var card = Card(Merged(column, sessions: 1));

        Assert.Equal("Move to Done", card.PrimaryQuickActionLabel);
        Assert.Equal(["Move to Done"], MovesInMenu(card), StringComparer.Ordinal);

        await card.RunPrimaryQuickActionAsync(Token);

        Assert.Equal((false, "Done"), (card.IsAskingAdvance, card.Column));
        Assert.Equal(["Done"], _moves, StringComparer.Ordinal);
    }

    [Fact]
    public void A_card_offers_done_once_its_pull_request_merges()
    {
        var open = BoardSamples.Card("crd_1", "To Do", "Rate limit the export", BoardSamples.Pr(42), sessions: 1);
        var card = Card(open);
        Assert.Equal("Move to In Progress", card.PrimaryQuickActionLabel);

        card.Update(Merged("To Do", sessions: 1));

        Assert.Equal("Move to Done", card.PrimaryQuickActionLabel);
    }

    // the same rule as Sindri's own move of a merged card (BoardDoneColumn.Of): Done, else the last column
    [Theory]
    [InlineData("Done", "To Do", "Merged", "Done")]
    [InlineData("Done", "To Do", "Closed", "Done")]
    [InlineData("Released", "To Do", "In Review", "Released")]
    [InlineData("QA", "To Do", "In Review", "QA")]
    [InlineData("Done", "To Do", "Done", "Drafts")]
    [InlineData("Shipped", "To Do", "In Progress", "Shipped")]
    public void The_button_picks_the_column_that_sindri_moves_merged_cards_to(string finished, params string[] columns)
    {
        var card = Card(Merged("To Do", sessions: 1), columns);

        Assert.Equal(("Move to " + finished, finished), (card.PrimaryQuickActionLabel, card.PrimaryQuickAction?.TargetColumn));
        Assert.Equal(["Move to " + finished], MovesInMenu(card), StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_ended_agent_leaves_done_on_the_button_and_resume_in_the_menu()
    {
        var card = Card(Merged("In Progress") with { AgentEnded = true });

        Assert.Equal("Move to Done", card.PrimaryQuickActionLabel);
        var resume = Assert.Single(card.QuickActionMenuItems, static a => string.Equals(a.Label, Labels.RailResume, StringComparison.Ordinal));
        Assert.True(resume.IsEnabledFor(card));

        await card.ExecuteQuickActionAsync(resume, Token);

        Assert.Equal(["crd_1"], _starts, StringComparer.Ordinal);
        Assert.Empty(_moves);
    }

    [Theory]
    [InlineData("Done", "To Do", "In Progress", "Done")]
    [InlineData("Released", "To Do", "In Progress", "Released")]
    public async Task A_second_press_after_the_move_starts_no_agent(string finished, params string[] columns)
    {
        var card = Card(Merged("To Do") with { AgentEnded = true }, columns);

        await card.RunPrimaryQuickActionAsync(Token);
        await card.RunPrimaryQuickActionAsync(Token);

        Assert.Equal(finished, card.Column);
        Assert.Equal([finished], _moves, StringComparer.Ordinal);
        Assert.Empty(_starts);
    }

    [Theory]
    [InlineData("Done", null, false)]
    [InlineData("Shipped", null, false)]
    [InlineData("Released", true, false)]
    [InlineData("Released", true, true)]
    [InlineData("Released", false, false)]
    public async Task A_finished_card_brings_its_agent_back_from_the_menu_alone(string finished, bool? merged, bool lost)
    {
        var card = Card(Ending(finished, merged) with { AgentEnded = true }, ["To Do", finished]);
        card.ConversationLost = lost;

        Assert.NotEqual(BoardCardQuickActionKind.Wake, card.PrimaryQuickAction?.Kind);
        var wake = Assert.Single(card.QuickActionMenuItems, static a => a.Kind == BoardCardQuickActionKind.Wake);
        Assert.Equal((lost ? Labels.RailStart : Labels.RailResume, true), (wake.Label, wake.IsEnabledFor(card)));

        await card.ExecuteQuickActionAsync(wake, Token);

        Assert.Equal(["crd_1"], _starts, StringComparer.Ordinal);
    }

    // Merge runs a workflow, as it does for a finished card whose agent never ended
    [Theory]
    [InlineData("Done", true, "Merge")]
    [InlineData("Done", false, "Open PR")]
    [InlineData("Shipped", true, "Merge")]
    [InlineData("Shipped", false, "Open PR")]
    public void An_open_pull_request_in_a_done_column_offers_neither_resume_nor_start(string finished, bool workflow, string offered)
    {
        var card = Card(OpenPull(finished), ["To Do", finished], bound: workflow);

        Assert.Equal(offered, card.PrimaryQuickActionLabel);
        Assert.True(card.IsRailSecond);
        _ = Assert.Single(card.QuickActionMenuItems, static a => a.Kind == BoardCardQuickActionKind.Wake);
    }

    [Theory]
    [InlineData("In Review", true)]
    [InlineData("In Review", false)]
    [InlineData("Released", true)]
    [InlineData("Released", false)]
    public void An_open_pull_request_in_a_last_column_with_another_name_is_not_finished(string last, bool workflow)
    {
        var card = Card(OpenPull(last), ["To Do", last], bound: workflow);

        Assert.Equal(Labels.RailResume, card.PrimaryQuickActionLabel);
        Assert.False(card.IsRailSecond);
        Assert.DoesNotContain(card.QuickActionMenuItems, static a => a.Kind == BoardCardQuickActionKind.Wake);
    }

    [Theory]
    [InlineData("Done")]
    [InlineData("Released")]
    public void A_refused_resume_in_a_finished_column_is_nowhere(string finished)
    {
        var card = Card(Merged(finished) with { AgentEnded = true, ResumeRefusal = _refused }, ["To Do", finished]);

        Assert.True(card.ShowsResumeRefusal);
        Assert.NotEqual(BoardCardQuickActionKind.Wake, card.PrimaryQuickAction?.Kind);
        Assert.DoesNotContain(card.QuickActionMenuItems, static a => a.Kind == BoardCardQuickActionKind.Wake);
    }

    [Theory]
    [InlineData("Done", null)]
    [InlineData("Released", true)]
    [InlineData("Released", false)]
    public void A_finished_card_that_never_had_an_agent_offers_no_start(string finished, bool? merged)
    {
        var card = Card(Ending(finished, merged), ["To Do", finished]);

        Assert.NotEqual(BoardCardQuickActionKind.Wake, card.PrimaryQuickAction?.Kind);
    }

    // a board may end with a column for work, and a column that only a card names is drawn last
    [Theory]
    [InlineData("In Progress", false)]
    [InlineData("In Progress", true)]
    [InlineData("To Do", false)]
    [InlineData("Released", false)]
    [InlineData("Released", true)]
    public void The_last_column_alone_does_not_finish_a_card(string last, bool ended)
    {
        var card = Card(Ending(last, merged: null) with { AgentEnded = ended }, ["Backlog", last]);

        Assert.Equal(ended ? Labels.RailResume : Labels.RailStart, card.PrimaryQuickActionLabel);
        Assert.False(card.IsRailSecond);
    }

    [Fact]
    public void A_refused_resume_leaves_done_on_the_button_with_the_arrow_and_no_resume_in_the_menu()
    {
        var card = Card(Merged("In Progress") with { AgentEnded = true, ResumeRefusal = _refused });

        Assert.True(card.ShowsResumeRefusal);
        Assert.Equal(("Move to Done", true), (card.PrimaryQuickActionLabel, card.CanRunPrimaryQuickAction));
        Assert.Equal("▾", card.ColumnMenuText);
        Assert.DoesNotContain(card.QuickActionMenuItems, static a => a is null || a.Kind == BoardCardQuickActionKind.Wake);
    }

    [Fact]
    public void A_columns_workflow_leaves_done_on_the_button_and_the_run_in_the_menu()
    {
        foreach (var column in _unfinished)
        {
            var card = Card(Merged(column, sessions: 1), bound: true);

            Assert.Equal("Move to Done", card.PrimaryQuickActionLabel);
            Assert.Contains(card.QuickActionMenuItems, static a => string.Equals(a.WorkflowSlug, "build-it", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("To Do")]
    [InlineData("In Review")]
    public void No_move_stands_in_front_of_an_open_question(string column)
    {
        var asks = new BoardCardRunSummaryView("build@1:1", "build", "waiting", StartedAt: BoardSamples.Noon, WaitingQuestion: "Ship it?");

        var card = Card(Merged(column, sessions: 1) with { LatestRun = asks });

        Assert.True(card.HasWaitingQuestion);
        Assert.False(card.HasPrimaryQuickAction);
        Assert.Equal(["Move to Done"], MovesInMenu(card), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_hands_off_card_still_moves_because_a_person_presses()
    {
        var served = Merged("In Progress", sessions: 1);
        var card = Card(served with { Card = served.Card with { HandsOff = true } });

        Assert.Equal((true, "Move to Done", true, "Move to Done"), (card.IsHandsOff, card.PrimaryQuickActionLabel, card.CanRunPrimaryQuickAction, card.PrimaryQuickActionTip));

        await card.RunPrimaryQuickActionAsync(Token);

        Assert.Equal(["Done"], _moves, StringComparer.Ordinal);
    }

    [Fact]
    public void A_run_that_did_not_do_the_work_holds_the_next_column_and_not_done()
    {
        var stopped = new BoardCardRunSummaryView("build@1:1", "build", "succeeded") { Outcome = new RunOutcomeView("stopped", "Nothing was built.", "person") };

        var card = Card(Merged("In Progress", sessions: 1) with { LatestRun = stopped });

        Assert.True(card.HoldsNextColumn);
        Assert.Equal("Move to Done", card.PrimaryQuickActionLabel);
    }

    [Theory]
    [InlineData("Done", "To Do", "Done", "Drafts")]
    [InlineData("Merged", "To Do", "Merged", "Done")]
    [InlineData("Released", "To Do", "Released")]
    [InlineData("In Review", "To Do", "In Review")]
    public void A_merged_card_in_a_finished_column_offers_no_move_and_no_run(string column, params string[] columns)
    {
        var card = Card(Merged(column, sessions: 1), columns, bound: true);

        Assert.DoesNotContain(card.PrimaryQuickAction?.Kind, new BoardCardQuickActionKind?[] { BoardCardQuickActionKind.MoveToColumn, BoardCardQuickActionKind.RunWorkflow });
        Assert.Empty(MovesInMenu(card));
    }
}
