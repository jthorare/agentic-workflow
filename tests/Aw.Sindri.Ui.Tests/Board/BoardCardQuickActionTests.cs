using System.Net;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>
/// Clawban-style Quick Action buttons on stored board cards:
/// column-aware primary labels &amp; targets (bound vs unbound &amp; convention workflows),
/// workflow payload dispatch, column advance moves, Hands-off automation pause/resume,
/// in-flight double-submit guard, and inline feedback/error reporting.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardQuickActionTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static readonly IReadOnlyList<string> _sixColumns =
        ["Backlog", "To Do", "In Progress", "Drafts", "In Review", "Done"];

    private readonly FakeSindriApi _server = new();
    private readonly FakeLauncher _launcher = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoardBindingRowView EnterBinding(string column, string workflow, bool paused = false, bool disabled = false) =>
        new(
            "bnd_" + column.ToLowerInvariant().Replace(' ', '_'),
            "brd_qa",
            column,
            "enter",
            ActionName: null,
            Filter: null,
            workflow,
            WorkflowRevision: 1,
            SpecHash: "sha256:test",
            Repo: "acme/app",
            InputMap: null,
            OutcomeDestination: null,
            Paused: paused,
            Disabled: disabled,
            Revision: 1,
            UpdatedAt: BoardSamples.Noon);

    private static ComposedBoardView SixColumnBoard(params BoardCardView[] cards) =>
        new(
            new BoardRowView("brd_qa", "Clawban", _sixColumns, "acme/app"),
            cards,
            [BoardSamples.PrOnly(BoardSamples.Pr(99, "Unbound PR"))],
            LeftBehind: 0,
            BoardSamples.Github);

    private async Task<BoardHubViewModel> OpenBoard(ComposedBoardView board, params BoardBindingRowView[] bindings)
    {
        _server.SeedBoards(board);
        if (bindings.Length > 0)
        {
            _server.SeedBoardBindings(board.Board.Id, bindings);
        }

        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), _launcher);
        await hub.Refresh(_url, Token);
        return hub;
    }

    [Theory]
    [InlineData("Backlog")]
    [InlineData("To Do")]
    [InlineData("In Progress")]
    [InlineData("Drafts")]
    [InlineData("In Review")]
    [InlineData("Done")]
    public void No_button_whose_name_begins_with_Start_only_moves_a_card(string column)
    {
        foreach (var sessions in new[] { 0, 1 })
        {
            var card = new BoardCardViewModel(BoardSamples.Card("crd_1", column, "Plan the route", sessions: sessions), new BoardCardPorts(static (_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri));
            card.SetQuickActionContext(new BoardCardQuickActionContext(["Backlog", "To Do", "In Progress", "Drafts", "In Review", "Done"], [], new HashSet<string>(StringComparer.Ordinal)));
            var offered = card.QuickActionMenuItems.Append(card.PrimaryQuickAction).OfType<BoardCardQuickAction>();

            Assert.DoesNotContain(offered, static a => a.Label.StartsWith("Start", StringComparison.Ordinal) && a.Kind == BoardCardQuickActionKind.MoveToColumn);
        }
    }

    [Theory]
    [InlineData("Backlog", "Move to To Do", "To Do")]
    [InlineData("To Do", "Move to In Progress", "In Progress")]
    [InlineData("In Progress", "Move to Drafts", "Drafts")]
    [InlineData("Drafts", "Move to In Review", "In Review")]
    [InlineData("In Review", "Move to Done", "Done")]
    public void Primary_quick_action_defaults_by_column_without_bound_workflows(
        string column,
        string expectedLabel,
        string expectedTarget)
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", column, "Build quick actions", sessions: 1), new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri));
        var ctx = new BoardCardQuickActionContext(_sixColumns, [], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        card.SetQuickActionContext(ctx);

        Assert.NotNull(card.PrimaryQuickAction);
        Assert.Equal((expectedLabel, BoardCardQuickActionKind.MoveToColumn, expectedTarget, false), (card.PrimaryQuickAction.Label, card.PrimaryQuickAction.Kind, card.PrimaryQuickAction.TargetColumn, card.IsPrimaryQuickActionWorkflow));
    }

    [Theory]
    [InlineData("Backlog", "wf-intake", "Start Design")]
    [InlineData("To Do", "wf-design", "Design")]
    [InlineData("In Progress", "wf-build", "Build")]
    [InlineData("Done", "wf-merge", "Merge")]
    public void Primary_quick_action_uses_bound_enter_workflow_label_and_slug_for_intake_and_done_columns(
        string column,
        string workflowSlug,
        string expectedLabel)
    {
        var pr = string.Equals(column, "Done", StringComparison.Ordinal) ? BoardSamples.Pr(12) : null;   // Merge needs an open PR (#5951)
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", column, "Build quick actions", pr, sessions: 1), new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri));
        var ctx = new BoardCardQuickActionContext(_sixColumns, [EnterBinding(column, workflowSlug)], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        card.SetQuickActionContext(ctx);

        Assert.NotNull(card.PrimaryQuickAction);
        Assert.Equal((expectedLabel, BoardCardQuickActionKind.RunWorkflow, workflowSlug, true), (card.PrimaryQuickAction.Label, card.PrimaryQuickAction.Kind, card.PrimaryQuickAction.WorkflowSlug, card.IsPrimaryQuickActionWorkflow));
    }

    [Theory]
    [InlineData("Drafts", "wf-drafts", "Move to In Review", "In Review")]
    [InlineData("In Review", "wf-champion", "Move to Done", "Done")]
    public void Primary_quick_action_for_Drafts_and_In_Review_advances_to_next_column_even_when_workflow_is_bound(
        string column,
        string workflowSlug,
        string expectedLabel,
        string expectedTarget)
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", column, "Build quick actions", sessions: 1), new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri));
        var ctx = new BoardCardQuickActionContext(_sixColumns, [EnterBinding(column, workflowSlug)], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        card.SetQuickActionContext(ctx);

        Assert.NotNull(card.PrimaryQuickAction);
        Assert.Equal((expectedLabel, BoardCardQuickActionKind.MoveToColumn, expectedTarget, false), (card.PrimaryQuickAction.Label, card.PrimaryQuickAction.Kind, card.PrimaryQuickAction.TargetColumn, card.IsPrimaryQuickActionWorkflow));
        Assert.Contains(card.QuickActionMenuItems, a => a.Kind == BoardCardQuickActionKind.RunWorkflow && string.Equals(a.WorkflowSlug, workflowSlug, StringComparison.Ordinal));
    }

    [Fact]
    public void Drafts_and_In_Review_advance_with_convention_workflows_and_fall_back_when_last_column()
    {
        var ports = new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri);
        var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            BoardCardQuickActionResolver.DraftsDefaultWorkflow,
            BoardCardQuickActionResolver.InReviewDefaultWorkflow,
        };
        var withConventions = new BoardCardQuickActionContext(_sixColumns, [], active);

        var drafts = new BoardCardViewModel(BoardSamples.Card("crd_d", "Drafts", "Draft PR", sessions: 1), ports);
        drafts.SetQuickActionContext(withConventions);
        Assert.Equal(("Move to In Review", "In Review"), (drafts.PrimaryQuickActionLabel, drafts.PrimaryQuickAction!.TargetColumn));
        Assert.Contains(drafts.QuickActionMenuItems, static a => string.Equals(a.Label, "Run Review", StringComparison.Ordinal));

        var review = new BoardCardViewModel(BoardSamples.Card("crd_r", "In Review", "Review PR", sessions: 1), ports);
        review.SetQuickActionContext(withConventions);
        Assert.Equal(("Move to Done", "Done"), (review.PrimaryQuickActionLabel, review.PrimaryQuickAction!.TargetColumn));
        Assert.Contains(review.QuickActionMenuItems, static a => string.Equals(a.Label, "Run Champion", StringComparison.Ordinal));

        drafts.SetQuickActionContext(new BoardCardQuickActionContext(["Backlog", "Drafts"], [], active));
        Assert.Equal(("Review", BoardCardQuickActionResolver.DraftsDefaultWorkflow), (drafts.PrimaryQuickActionLabel, drafts.PrimaryQuickAction!.WorkflowSlug));

        review.SetQuickActionContext(new BoardCardQuickActionContext(["Backlog", "In Review"], [], active));
        Assert.Equal(("Champion", BoardCardQuickActionResolver.InReviewDefaultWorkflow), (review.PrimaryQuickActionLabel, review.PrimaryQuickAction!.WorkflowSlug));
    }

    [Fact]
    public void Done_card_resolves_convention_workflow_or_open_PR()
    {
        var ports = new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri);
        var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { BoardCardQuickActionResolver.DoneDefaultWorkflow };
        var withConventions = new BoardCardQuickActionContext(_sixColumns, [], active);
        var emptyConventions = new BoardCardQuickActionContext(_sixColumns, [], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        var doneWithConvention = new BoardCardViewModel(BoardSamples.Card("crd_m", "Done", "Shipped", BoardSamples.Pr(54), sessions: 1), ports);
        doneWithConvention.SetQuickActionContext(withConventions);
        Assert.Equal(("Merge", BoardCardQuickActionResolver.DoneDefaultWorkflow), (doneWithConvention.PrimaryQuickActionLabel, doneWithConvention.PrimaryQuickAction!.WorkflowSlug));

        var doneWithPr = new BoardCardViewModel(BoardSamples.Card("crd_p", "Done", "Shipped", BoardSamples.Pr(55), sessions: 1), ports);
        doneWithPr.SetQuickActionContext(emptyConventions);
        Assert.Equal((Labels.BoardOpenPr, BoardCardQuickActionKind.OpenLink), (doneWithPr.PrimaryQuickActionLabel, doneWithPr.PrimaryQuickAction!.Kind));

        var donePlain = new BoardCardViewModel(BoardSamples.Card("crd_plain", "Done", "Local chore", sessions: 1), ports);
        donePlain.SetQuickActionContext(emptyConventions);
        Assert.Equal((false, true), (donePlain.HasPrimaryQuickAction, donePlain.ShowQuickAction));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_done_card_with_no_open_PR_offers_no_merge(bool bound)   // GH-5951
    {
        var ports = new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri);
        var context = new BoardCardQuickActionContext(
            _sixColumns,
            bound ? [EnterBinding("Done", BoardCardQuickActionResolver.DoneDefaultWorkflow)] : [],
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { BoardCardQuickActionResolver.DoneDefaultWorkflow });
        var sample = BoardSamples.Card("crd_merged", "Done", "Shipped", sessions: 1);
        var merged = new BoardCardViewModel(sample with { Card = sample.Card with { PrimaryPr = "acme/app#54" } }, ports);   // a merged PR is not among the open ones

        merged.SetQuickActionContext(context);

        Assert.NotEqual("Merge", merged.PrimaryQuickActionLabel, StringComparer.Ordinal);
        Assert.DoesNotContain(merged.QuickActionMenuItems, static a => string.Equals(a.Label, "Merge", StringComparison.Ordinal));
    }

    [Fact]
    public void PR_only_cards_expose_advance_quick_actions_while_session_only_cards_stay_pinned()
    {
        var ports = new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri);
        var ctx = new BoardCardQuickActionContext(
            _sixColumns,
            [EnterBinding("Drafts", BoardCardQuickActionResolver.DraftsDefaultWorkflow), EnterBinding("In Review", BoardCardQuickActionResolver.InReviewDefaultWorkflow)],
            new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        var prOnlyDraft = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(98, "Draft radar PR", draft: true)), ports);
        prOnlyDraft.SetQuickActionContext(ctx);
        Assert.Equal((true, true, "Move to In Review", "In Review"), (prOnlyDraft.ShowQuickAction, prOnlyDraft.HasPrimaryQuickAction, prOnlyDraft.PrimaryQuickAction?.Label, prOnlyDraft.PrimaryQuickAction?.TargetColumn));

        var prOnlyReview = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(99)), ports);
        prOnlyReview.SetQuickActionContext(ctx);
        Assert.Equal((true, true, "Move to Done", "Done"), (prOnlyReview.ShowQuickAction, prOnlyReview.HasPrimaryQuickAction, prOnlyReview.PrimaryQuickAction?.Label, prOnlyReview.PrimaryQuickAction?.TargetColumn));

        var sessionOnly = new BoardCardViewModel(new BoardSessionOnlyCardView("sess:claude-code/s1", "In Progress", "Active session", IssueKey: null, "claude-code", "running", ["claude-code/s1"]), ports);
        sessionOnly.SetQuickActionContext(ctx);
        Assert.Equal((false, false, 0), (sessionOnly.ShowQuickAction, sessionOnly.HasPrimaryQuickAction, sessionOnly.QuickActionMenuItems.Count));
    }

    [Fact]
    public void Paused_or_disabled_bindings_are_ignored_when_resolving_quick_actions()
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", "To Do", "Spec", sessions: 1), new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri));
        var ctx = new BoardCardQuickActionContext(
            _sixColumns,
            [EnterBinding("To Do", "paused-wf", paused: true), EnterBinding("To Do", "disabled-wf", disabled: true)],
            new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        card.SetQuickActionContext(ctx);

        Assert.Equal(("Move to In Progress", BoardCardQuickActionKind.MoveToColumn, "In Progress"), (card.PrimaryQuickAction?.Label, card.PrimaryQuickAction?.Kind, card.PrimaryQuickAction?.TargetColumn));
    }

    [Fact]
    public async Task Primary_quick_action_runs_bound_workflow_with_card_payload_and_shows_inline_feedback()
    {
        var hub = await OpenBoard(
            SixColumnBoard(BoardSamples.Card("crd_todo", "To Do", "Design quick actions", BoardSamples.Pr(42, "Design quick actions"), issue: "SIN-120", sessions: 1)),
            EnterBinding("To Do", "stage-design-doc"));
        var card = hub.Columns[1].Cards.Single();

        Assert.Equal(("Design", true, true), (card.PrimaryQuickActionLabel, card.IsPrimaryQuickActionWorkflow, card.CanRunPrimaryQuickAction));

        await card.RunPrimaryQuickActionAsync(Token);

        var (slug, payload) = Assert.Single(_server.StartedWorkflowPayloads);
        Assert.Equal("stage-design-doc", slug);
        Assert.NotNull(payload);
        using var doc = JsonDocument.Parse(payload);
        Assert.Equal("crd_todo", doc.RootElement.GetProperty("cardId").GetString());
        Assert.Equal("Design quick actions", doc.RootElement.GetProperty("title").GetString());
        Assert.Equal("SIN-120", doc.RootElement.GetProperty("issueKey").GetString());
        Assert.Equal("acme/app#42", doc.RootElement.GetProperty("primaryPr").GetString());
        Assert.Equal("Started stage-design-doc", card.QuickActionStatusText);
        Assert.False(card.HasNote);
    }

    [Fact]
    public async Task The_moved_message_goes_when_the_card_moves_on_from_the_column_it_names()
    {
        var hub = await OpenBoard(SixColumnBoard(BoardSamples.Card("crd_backlog", "Backlog", "Scope card actions", issue: "SIN-121", sessions: 1)));
        var card = hub.Columns[0].Cards.Single();
        await card.RunPrimaryQuickActionAsync(Token);

        card.Update(BoardSamples.Card("crd_backlog", "To Do", "Scope card actions", issue: "SIN-121", sessions: 1));
        Assert.Equal("Moved to To Do", card.QuickActionStatusText);

        card.Update(BoardSamples.Card("crd_backlog", "Drafts", "Scope card actions", issue: "SIN-121", sessions: 1));   // Auto-move took it further (issue 5567)
        Assert.Equal(string.Empty, card.QuickActionStatusText);
    }

    [Fact]
    public async Task Primary_quick_action_on_Backlog_moves_card_to_To_Do()
    {
        var hub = await OpenBoard(
            SixColumnBoard(BoardSamples.Card("crd_backlog", "Backlog", "Scope card actions", issue: "SIN-121", sessions: 1)));
        var card = hub.Columns[0].Cards.Single();

        Assert.Equal(("Move to To Do", BoardCardQuickActionKind.MoveToColumn, "To Do"), (card.PrimaryQuickActionLabel, card.PrimaryQuickAction?.Kind, card.PrimaryQuickAction?.TargetColumn));

        await card.RunPrimaryQuickActionAsync(Token);

        Assert.Contains("move-card crd_backlog|To Do", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal("To Do", card.Column);
        Assert.Equal("Moved to To Do", card.QuickActionStatusText);
        Assert.Empty(_server.StartedWorkflows);
    }

    [Fact]
    public async Task Secondary_menu_exposes_stage_actions_and_toggling_HandsOff_disables_and_resumes_automation()
    {
        var hub = await OpenBoard(
            SixColumnBoard(
                BoardSamples.Card("crd_draft", "Drafts", "Draft PR", BoardSamples.Pr(71), rexBlocks: ["blk_71"], sessions: 1),
                BoardSamples.Card("crd_rev", "In Review", "Review PR", BoardSamples.Pr(72), sessions: 1)),
            EnterBinding("Drafts", "custom-drafts-review"),
            EnterBinding("In Review", "stage-in-review-champion"));

        var draftCard = hub.Columns[3].Cards.Single(static c => !c.IsPrOnly);
        var reviewCard = hub.Columns[4].Cards.Single(static c => !c.IsPrOnly);

        Assert.Equal(
            ["Move to In Review", Labels.BoardQuickActionRunColumnWorkflow, "Fix CI", "Run Review", Labels.BoardQuickActionPauseAutomation, Labels.BoardOpenInRex, Labels.BoardRemoveCard],
            draftCard.QuickActionMenuItems.Select(static a => a.Label),
            StringComparer.Ordinal);
        Assert.Equal(
            ["Move to Done", Labels.BoardQuickActionRunColumnWorkflow, "Address Review", Labels.BoardQuickActionPauseAutomation, Labels.BoardOpenInRex, Labels.BoardRemoveCard],
            reviewCard.QuickActionMenuItems.Select(static a => a.Label),
            StringComparer.Ordinal);

        // Pause automation via quick action menu
        var pause = draftCard.QuickActionMenuItems.Single(static a => a.Kind == BoardCardQuickActionKind.ToggleHandsOff);
        await draftCard.ExecuteQuickActionAsync(pause, Token);
        Assert.Contains("hands-off crd_draft|on", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal((true, false, Labels.BoardQuickActionPausedTip, Labels.BoardQuickActionPausedFeedback), (draftCard.IsHandsOff, draftCard.CanRunPrimaryQuickAction, draftCard.PrimaryQuickActionTip, draftCard.QuickActionStatusText));
        Assert.All(draftCard.QuickActionMenuItems.Where(static a => a.IsAutomation), a => Assert.False(a.IsEnabledFor(draftCard)));

        // Calling primary or workflow action while Hands-off is on is a no-op
        await draftCard.RunPrimaryQuickActionAsync(Token);
        await draftCard.ExecuteQuickActionAsync(draftCard.QuickActionMenuItems.Single(static a => a.Label == Labels.BoardQuickActionRunColumnWorkflow), Token);
        Assert.Empty(_server.StartedWorkflows);

        // Resume automation via quick action menu
        var resume = draftCard.QuickActionMenuItems.Single(static a => a.Kind == BoardCardQuickActionKind.ToggleHandsOff);
        Assert.Equal((Labels.BoardQuickActionResumeAutomation, true), (resume.Label, resume.IsEnabledFor(draftCard)));
        await draftCard.ExecuteQuickActionAsync(resume, Token);
        Assert.Contains("hands-off crd_draft|off", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal((false, true, Labels.BoardQuickActionResumedFeedback), (draftCard.IsHandsOff, draftCard.CanRunPrimaryQuickAction, draftCard.QuickActionStatusText));
    }

    [Fact]
    public async Task In_flight_quick_action_prevents_double_submit_and_surfaces_refusals_without_crashing()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.StartWorkflowRunGate = gate;
        _server.StartWorkflowRunAnswer = RouteAnswer.Problem("workflows-slug-runs", "not-active");
        var hub = await OpenBoard(
            SixColumnBoard(BoardSamples.Card("crd_prog", "In Progress", "Implement feature", sessions: 1)),
            EnterBinding("In Progress", "stage-build"));
        var card = hub.Columns[2].Cards.Single();

        var first = card.RunPrimaryQuickActionAsync(Token);
        Assert.Equal((true, false, false, Labels.BoardQuickActionRunning), (card.IsRunningQuickAction, card.CanRunPrimaryQuickAction, card.CanOpenQuickActionMenu, card.PrimaryQuickActionDisplayText));

        var second = card.RunPrimaryQuickActionAsync(Token);
        gate.SetResult();
        await Task.WhenAll(first, second);

        _ = Assert.Single(_server.StartedWorkflows);
        Assert.Equal((false, true, true, false), (card.IsRunningQuickAction, card.CanRunPrimaryQuickAction, card.HasNote, card.HasQuickActionStatus));
        Assert.Contains("SND-GRAPH-105", card.NoteText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hub_discovers_active_convention_stage_workflows_on_board_open()
    {
        _server.WorkflowsAnswer = new RouteAnswer(
            HttpStatusCode.OK,
            """{"workflows":[{"slug":"stage-drafts-review-3x","name":"Drafts Review 3x","activeRevision":2,"latestRevision":2,"changedBy":"owner","changedAt":"2026-12-16T12:00:00Z"},{"slug":"stage-in-review-champion","name":"PR Champion","activeRevision":1,"latestRevision":1,"changedBy":"owner","changedAt":"2026-12-16T12:00:00Z"},{"slug":"stage-done-merge-gate","name":"Merge Gate","activeRevision":1,"latestRevision":1,"changedBy":"owner","changedAt":"2026-12-16T12:00:00Z"}]}""");

        var hub = await OpenBoard(
            SixColumnBoard(
                BoardSamples.Card("crd_d", "Drafts", "Draft", sessions: 1),
                BoardSamples.Card("crd_r", "In Review", "Review", sessions: 1),
                BoardSamples.Card("crd_done", "Done", "Done", BoardSamples.Pr(88), sessions: 1)));

        var draft = hub.Columns[3].Cards.Single(static c => !c.IsPrOnly);
        var review = hub.Columns[4].Cards.Single(static c => !c.IsPrOnly);
        var done = hub.Columns[5].Cards.Single(static c => !c.IsPrOnly);

        Assert.Equal(("Move to In Review", "In Review"), (draft.PrimaryQuickActionLabel, draft.PrimaryQuickAction?.TargetColumn));
        Assert.Equal(("Move to Done", "Done"), (review.PrimaryQuickActionLabel, review.PrimaryQuickAction?.TargetColumn));
        Assert.Equal(("Merge", "stage-done-merge-gate"), (done.PrimaryQuickActionLabel, done.PrimaryQuickAction?.WorkflowSlug));
    }

    [Fact]
    public async Task Advancing_stored_cards_from_Drafts_to_In_Review_and_In_Review_to_Done_moves_cleanly_with_bound_workflows()
    {
        var hub = await OpenBoard(
            SixColumnBoard(
                BoardSamples.Card("crd_draft", "Drafts", "Stored draft PR", BoardSamples.Pr(71, "Stored draft PR", draft: true), sessions: 1),
                BoardSamples.Card("crd_rev", "In Review", "Stored review PR", BoardSamples.Pr(72, "Stored review PR"), sessions: 1)),
            EnterBinding("Drafts", "stage-drafts-review-3x"),
            EnterBinding("In Review", "stage-in-review-champion"));

        var storedDraft = hub.Columns[3].Cards.Single(static c => string.Equals(c.Id, "crd_draft", StringComparison.Ordinal));
        Assert.Equal(("Move to In Review", "In Review"), (storedDraft.PrimaryQuickActionLabel, storedDraft.PrimaryQuickAction?.TargetColumn));
        await storedDraft.RunPrimaryQuickActionAsync(Token);
        Assert.Contains("move-card crd_draft|In Review", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal("In Review", storedDraft.Column);

        var storedReview = hub.Columns[4].Cards.Single(static c => string.Equals(c.Id, "crd_rev", StringComparison.Ordinal));
        Assert.Equal(("Move to Done", "Done"), (storedReview.PrimaryQuickActionLabel, storedReview.PrimaryQuickAction?.TargetColumn));
        await storedReview.RunPrimaryQuickActionAsync(Token);
        await storedReview.ConfirmAdvanceAsync(Token);   // its PR is open, so it asks (#6340)
        Assert.Contains("move-card crd_rev|Done", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal("Done", storedReview.Column);
    }

    [Fact]
    public async Task Advancing_PR_only_cards_from_Drafts_to_In_Review_and_In_Review_to_Done_promotes_and_moves_without_duplication()
    {
        var board = new ComposedBoardView(
            new BoardRowView("brd_qa", "Clawban", _sixColumns, "acme/app"),
            [],
            [
                BoardSamples.PrOnly(BoardSamples.Pr(27481, "Unified multi-subscription turn execution", draft: true)),
                BoardSamples.PrOnly(BoardSamples.Pr(27482, "Ready radar PR")),
            ],
            LeftBehind: 0,
            BoardSamples.Github);

        var hub = await OpenBoard(
            board,
            EnterBinding("Drafts", "stage-drafts-review-3x"),
            EnterBinding("In Review", "stage-in-review-champion"));

        var prOnlyDraft = hub.Columns[3].Cards.Single(static c => c.IsPrOnly);
        Assert.Equal(("Move to In Review", "In Review"), (prOnlyDraft.PrimaryQuickActionLabel, prOnlyDraft.PrimaryQuickAction?.TargetColumn));
        await prOnlyDraft.RunPrimaryQuickActionAsync(Token);

        Assert.Contains("add-card brd_qa|Drafts|Unified multi-subscription turn execution|acme/app#27481", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Contains("move-card crd_new_1|In Review", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Empty(hub.Columns[3].Cards);
        var promotedDraft = Assert.Single(hub.Columns[4].Cards, static c => string.Equals(c.PrimaryPr, "acme/app#27481", StringComparison.Ordinal));
        Assert.Equal((false, "In Review"), (promotedDraft.IsPrOnly, promotedDraft.Column));

        var prOnlyReview = hub.Columns[4].Cards.Single(static c => c.IsPrOnly);
        Assert.Equal(("Move to Done", "Done"), (prOnlyReview.PrimaryQuickActionLabel, prOnlyReview.PrimaryQuickAction?.TargetColumn));
        await prOnlyReview.RunPrimaryQuickActionAsync(Token);
        await prOnlyReview.ConfirmAdvanceAsync(Token);

        Assert.Contains("add-card brd_qa|In Review|Ready radar PR|acme/app#27482", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Contains("move-card crd_new_2|Done", _server.BoardCallLog, StringComparer.Ordinal);
        var promotedReview = Assert.Single(hub.Columns[5].Cards, static c => string.Equals(c.PrimaryPr, "acme/app#27482", StringComparison.Ordinal));
        Assert.Equal((false, "Done"), (promotedReview.IsPrOnly, promotedReview.Column));
        Assert.DoesNotContain(hub.Columns.SelectMany(static c => c.All), static c => c.IsPrOnly);
    }

    [Fact]
    public async Task Running_a_workflow_quick_action_on_a_PR_only_card_auto_promotes_it_before_dispatching()
    {
        var hub = await OpenBoard(
            SixColumnBoard(),
            EnterBinding("In Review", "stage-in-review-champion"));
        var prOnly = hub.Columns[4].Cards.Single(static c => c.IsPrOnly);
        var addressReview = prOnly.QuickActionMenuItems.Single(static a => string.Equals(a.WorkflowSlug, BoardCardQuickActionResolver.AddressReviewWorkflow, StringComparison.Ordinal));

        await prOnly.ExecuteQuickActionAsync(addressReview, Token);

        Assert.Contains("add-card brd_qa|In Review|Unbound PR|acme/app#99", _server.BoardCallLog, StringComparer.Ordinal);
        var (slug, payload) = Assert.Single(_server.StartedWorkflowPayloads);
        Assert.Equal(BoardCardQuickActionResolver.AddressReviewWorkflow, slug);
        Assert.NotNull(payload);
        using var doc = JsonDocument.Parse(payload);
        Assert.Equal("crd_new_1", doc.RootElement.GetProperty("cardId").GetString());
        Assert.Equal("acme/app#99", doc.RootElement.GetProperty("primaryPr").GetString());
        var promoted = Assert.Single(hub.Columns[4].Cards, static c => string.Equals(c.PrimaryPr, "acme/app#99", StringComparison.Ordinal));
        Assert.False(promoted.IsPrOnly);
    }

    [Fact]
    public void Ordinal_column_progression_never_jumps_columns_even_with_custom_or_reordered_columns()
    {
        var ports = new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri);
        var customColumns = new[] { "Backlog", "Triage", "Spec", "In Progress", "In Review", "Done", "Drafts" };
        var ctx = new BoardCardQuickActionContext(customColumns, [], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        // Backlog must advance to Triage (index 1), never jumping to In Progress
        var backlog = new BoardCardViewModel(BoardSamples.Card("crd_b", "Backlog", "Item", sessions: 1), ports);
        backlog.SetQuickActionContext(ctx);
        Assert.Equal(("Move to Triage", "Triage"), (backlog.PrimaryQuickAction?.Label, backlog.PrimaryQuickAction?.TargetColumn));
        Assert.Equal("Triage", backlog.QuickActionMenuItems[0].TargetColumn);

        // In Progress must advance to In Review (index 4), never jumping past Done to Drafts at index 6
        var prog = new BoardCardViewModel(BoardSamples.Card("crd_p", "In Progress", "Item", sessions: 1), ports);
        prog.SetQuickActionContext(ctx);
        Assert.Equal(("Move to In Review", "In Review"), (prog.PrimaryQuickAction?.Label, prog.PrimaryQuickAction?.TargetColumn));
        Assert.Equal("In Review", prog.QuickActionMenuItems[0].TargetColumn);

        // Drafts at the end has no next ordinal column
        var drafts = new BoardCardViewModel(BoardSamples.Card("crd_d", "Drafts", "Item", sessions: 1), ports);
        drafts.SetQuickActionContext(ctx);
        Assert.Null(drafts.PrimaryQuickAction);
        Assert.DoesNotContain(drafts.QuickActionMenuItems, static a => a.Kind == BoardCardQuickActionKind.MoveToColumn);
    }
}
