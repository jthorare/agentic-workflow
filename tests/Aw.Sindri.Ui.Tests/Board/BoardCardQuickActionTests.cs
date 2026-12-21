using System.Net;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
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
    [InlineData("Backlog", "Start → To Do", "To Do")]
    [InlineData("To Do", "Start → In Progress", "In Progress")]
    [InlineData("In Progress", "Move to Drafts →", "Drafts")]
    [InlineData("Drafts", "Advance → In Review", "In Review")]
    [InlineData("In Review", "Advance → Done", "Done")]
    public void Primary_quick_action_defaults_by_column_without_bound_workflows(
        string column,
        string expectedLabel,
        string expectedTarget)
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", column, "Build quick actions"), new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri));
        var ctx = new BoardCardQuickActionContext(_sixColumns, [], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        card.SetQuickActionContext(ctx);

        Assert.NotNull(card.PrimaryQuickAction);
        Assert.Equal((expectedLabel, BoardCardQuickActionKind.MoveToColumn, expectedTarget, false), (card.PrimaryQuickAction.Label, card.PrimaryQuickAction.Kind, card.PrimaryQuickAction.TargetColumn, card.IsPrimaryQuickActionWorkflow));
    }

    [Theory]
    [InlineData("Backlog", "wf-intake", "Start Design")]
    [InlineData("To Do", "wf-design", "Design")]
    [InlineData("In Progress", "wf-build", "Build")]
    [InlineData("Drafts", "wf-drafts", "Review")]
    [InlineData("In Review", "wf-champion", "Champion")]
    [InlineData("Done", "wf-merge", "Merge")]
    public void Primary_quick_action_uses_bound_enter_workflow_label_and_slug_for_every_column(
        string column,
        string workflowSlug,
        string expectedLabel)
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", column, "Build quick actions"), new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri));
        var ctx = new BoardCardQuickActionContext(_sixColumns, [EnterBinding(column, workflowSlug)], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        card.SetQuickActionContext(ctx);

        Assert.NotNull(card.PrimaryQuickAction);
        Assert.Equal((expectedLabel, BoardCardQuickActionKind.RunWorkflow, workflowSlug, true), (card.PrimaryQuickAction.Label, card.PrimaryQuickAction.Kind, card.PrimaryQuickAction.WorkflowSlug, card.IsPrimaryQuickActionWorkflow));
    }

    [Fact]
    public void Done_card_and_convention_workflows_resolve_cleanly_and_pinned_cards_have_no_quick_action()
    {
        var ports = new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri);
        var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            BoardCardQuickActionResolver.DraftsDefaultWorkflow,
            BoardCardQuickActionResolver.InReviewDefaultWorkflow,
            BoardCardQuickActionResolver.DoneDefaultWorkflow,
        };
        var withConventions = new BoardCardQuickActionContext(_sixColumns, [], active);
        var emptyConventions = new BoardCardQuickActionContext(_sixColumns, [], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        var drafts = new BoardCardViewModel(BoardSamples.Card("crd_d", "Drafts", "Draft PR"), ports);
        drafts.SetQuickActionContext(withConventions);
        Assert.Equal(("Review", BoardCardQuickActionResolver.DraftsDefaultWorkflow), (drafts.PrimaryQuickAction?.Label, drafts.PrimaryQuickAction?.WorkflowSlug));

        var review = new BoardCardViewModel(BoardSamples.Card("crd_r", "In Review", "Review PR"), ports);
        review.SetQuickActionContext(withConventions);
        Assert.Equal(("Champion", BoardCardQuickActionResolver.InReviewDefaultWorkflow), (review.PrimaryQuickAction?.Label, review.PrimaryQuickAction?.WorkflowSlug));

        var doneWithConvention = new BoardCardViewModel(BoardSamples.Card("crd_m", "Done", "Shipped"), ports);
        doneWithConvention.SetQuickActionContext(withConventions);
        Assert.Equal(("Merge", BoardCardQuickActionResolver.DoneDefaultWorkflow), (doneWithConvention.PrimaryQuickAction?.Label, doneWithConvention.PrimaryQuickAction?.WorkflowSlug));

        var doneWithPr = new BoardCardViewModel(BoardSamples.Card("crd_p", "Done", "Shipped", BoardSamples.Pr(55)), ports);
        doneWithPr.SetQuickActionContext(emptyConventions);
        Assert.Equal((Labels.BoardOpenPr, BoardCardQuickActionKind.OpenLink), (doneWithPr.PrimaryQuickAction?.Label, doneWithPr.PrimaryQuickAction?.Kind));

        var donePlain = new BoardCardViewModel(BoardSamples.Card("crd_plain", "Done", "Local chore"), ports);
        donePlain.SetQuickActionContext(emptyConventions);
        Assert.Equal((false, true), (donePlain.HasPrimaryQuickAction, donePlain.ShowQuickAction));

        var prOnly = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(99)), ports);
        prOnly.SetQuickActionContext(withConventions);
        Assert.Equal((false, false, 0), (prOnly.ShowQuickAction, prOnly.HasPrimaryQuickAction, prOnly.QuickActionMenuItems.Count));
    }

    [Fact]
    public void Paused_or_disabled_bindings_are_ignored_when_resolving_quick_actions()
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", "To Do", "Spec"), new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri));
        var ctx = new BoardCardQuickActionContext(
            _sixColumns,
            [EnterBinding("To Do", "paused-wf", paused: true), EnterBinding("To Do", "disabled-wf", disabled: true)],
            new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        card.SetQuickActionContext(ctx);

        Assert.Equal(("Start → In Progress", BoardCardQuickActionKind.MoveToColumn, "In Progress"), (card.PrimaryQuickAction?.Label, card.PrimaryQuickAction?.Kind, card.PrimaryQuickAction?.TargetColumn));
    }

    [Fact]
    public async Task Primary_quick_action_runs_bound_workflow_with_card_payload_and_shows_inline_feedback()
    {
        var hub = await OpenBoard(
            SixColumnBoard(BoardSamples.Card("crd_todo", "To Do", "Design quick actions", BoardSamples.Pr(42, "Design quick actions"), issue: "SIN-120")),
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
        var hub = await OpenBoard(SixColumnBoard(BoardSamples.Card("crd_backlog", "Backlog", "Scope card actions", issue: "SIN-121")));
        var card = hub.Columns[0].Cards.Single();
        await card.RunPrimaryQuickActionAsync(Token);

        card.Update(BoardSamples.Card("crd_backlog", "To Do", "Scope card actions", issue: "SIN-121"));
        Assert.Equal("Moved to To Do", card.QuickActionStatusText);

        card.Update(BoardSamples.Card("crd_backlog", "Drafts", "Scope card actions", issue: "SIN-121"));   // Auto-move took it further (issue 5567)
        Assert.Equal(string.Empty, card.QuickActionStatusText);
    }

    [Fact]
    public async Task Primary_quick_action_on_Backlog_moves_card_to_To_Do()
    {
        var hub = await OpenBoard(
            SixColumnBoard(BoardSamples.Card("crd_backlog", "Backlog", "Scope card actions", issue: "SIN-121")));
        var card = hub.Columns[0].Cards.Single();

        Assert.Equal(("Start → To Do", BoardCardQuickActionKind.MoveToColumn, "To Do"), (card.PrimaryQuickActionLabel, card.PrimaryQuickAction?.Kind, card.PrimaryQuickAction?.TargetColumn));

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
                BoardSamples.Card("crd_draft", "Drafts", "Draft PR", BoardSamples.Pr(71), rexBlocks: ["blk_71"]),
                BoardSamples.Card("crd_rev", "In Review", "Review PR", BoardSamples.Pr(72))),
            EnterBinding("Drafts", "custom-drafts-review"),
            EnterBinding("In Review", "stage-in-review-champion"));

        var draftCard = hub.Columns[3].Cards.Single(static c => c.IsDraggable);
        var reviewCard = hub.Columns[4].Cards.Single(static c => c.IsDraggable);

        Assert.Equal(
            ["Advance → In Review", Labels.BoardQuickActionRunColumnWorkflow, "Fix CI", "Run Review", Labels.BoardQuickActionPauseAutomation, Labels.BoardOpenInRex],
            draftCard.QuickActionMenuItems.Select(static a => a.Label),
            StringComparer.Ordinal);
        Assert.Equal(
            ["Advance → Done", Labels.BoardQuickActionRunColumnWorkflow, "Address Review", Labels.BoardQuickActionPauseAutomation],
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
            SixColumnBoard(BoardSamples.Card("crd_prog", "In Progress", "Implement feature")),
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
            """{"workflows":[{"slug":"stage-drafts-review-3x","name":"Drafts Review 3x","activeRevision":2,"latestRevision":2,"changedBy":"owner","changedAt":"2026-12-16T12:00:00Z"},{"slug":"stage-in-review-champion","name":"PR Champion","activeRevision":1,"latestRevision":1,"changedBy":"owner","changedAt":"2026-12-16T12:00:00Z"},{"slug":"stage-done-merge-gate","name":"Merge Gate","activeRevision":null,"latestRevision":1,"changedBy":"owner","changedAt":"2026-12-16T12:00:00Z"}]}""");

        var hub = await OpenBoard(
            SixColumnBoard(
                BoardSamples.Card("crd_d", "Drafts", "Draft"),
                BoardSamples.Card("crd_r", "In Review", "Review"),
                BoardSamples.Card("crd_done", "Done", "Done", BoardSamples.Pr(88))));

        var draft = hub.Columns[3].Cards.Single(static c => c.IsDraggable);
        var review = hub.Columns[4].Cards.Single(static c => c.IsDraggable);
        var done = hub.Columns[5].Cards.Single(static c => c.IsDraggable);

        Assert.Equal(("Review", "stage-drafts-review-3x"), (draft.PrimaryQuickActionLabel, draft.PrimaryQuickAction?.WorkflowSlug));
        Assert.Equal(("Champion", "stage-in-review-champion"), (review.PrimaryQuickActionLabel, review.PrimaryQuickAction?.WorkflowSlug));
        Assert.Equal((Labels.BoardOpenPr, BoardCardQuickActionKind.OpenLink), (done.PrimaryQuickActionLabel, done.PrimaryQuickAction?.Kind));   // inactive workflow is skipped
    }

    [Fact]
    public void Ordinal_column_progression_never_jumps_columns_even_with_custom_or_reordered_columns()
    {
        var ports = new BoardCardPorts((_, _) => Task.FromResult<Error?>(null), _launcher.OpenUri);
        var customColumns = new[] { "Backlog", "Triage", "Spec", "In Progress", "In Review", "Done", "Drafts" };
        var ctx = new BoardCardQuickActionContext(customColumns, [], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        // Backlog must advance to Triage (index 1), never jumping to In Progress
        var backlog = new BoardCardViewModel(BoardSamples.Card("crd_b", "Backlog", "Item"), ports);
        backlog.SetQuickActionContext(ctx);
        Assert.Equal(("Start → Triage", "Triage"), (backlog.PrimaryQuickAction?.Label, backlog.PrimaryQuickAction?.TargetColumn));
        Assert.Equal("Triage", backlog.QuickActionMenuItems[0].TargetColumn);

        // In Progress must advance to In Review (index 4), never jumping past Done to Drafts at index 6
        var prog = new BoardCardViewModel(BoardSamples.Card("crd_p", "In Progress", "Item"), ports);
        prog.SetQuickActionContext(ctx);
        Assert.Equal(("Move to In Review →", "In Review"), (prog.PrimaryQuickAction?.Label, prog.PrimaryQuickAction?.TargetColumn));
        Assert.Equal("In Review", prog.QuickActionMenuItems[0].TargetColumn);

        // Drafts at the end has no next ordinal column
        var drafts = new BoardCardViewModel(BoardSamples.Card("crd_d", "Drafts", "Item"), ports);
        drafts.SetQuickActionContext(ctx);
        Assert.Null(drafts.PrimaryQuickAction);
        Assert.DoesNotContain(drafts.QuickActionMenuItems, static a => a.Kind == BoardCardQuickActionKind.MoveToColumn);
    }

    [Fact]
    public async Task StartCard_advances_Backlog_to_To_Do_ordinally_never_skipping_to_In_Progress()
    {
        var hub = await OpenBoard(
            SixColumnBoard(BoardSamples.Card("crd_backlog", "Backlog", "Ordinal start test", issue: "SIN-200")));
        var card = hub.Columns[0].Cards.Single();

        await card.Start(Token);

        Assert.Contains("move-card crd_backlog|To Do", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal("To Do", card.Column);
    }
}
