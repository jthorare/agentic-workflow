using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A board card (boards spec D14): a PR-only card is draggable and auto-promotes on move, live-session cards stay pinned, titles are cleaned, links open only when https, and actions are Open in Rex and the Open PR popover.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardViewModelTests
{
    private readonly FakeLauncher _launcher = new();
    private readonly FakeTimeProvider _clock = new(BoardSamples.Noon);
    private readonly List<string> _focused = [];
    private readonly List<string> _focusedSessions = [];
    private Error? _rexError;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BoardCardPorts Ports => new(
        (block, _) =>
        {
            _focused.Add(block);
            return Task.FromResult(_rexError);
        },
        _launcher.OpenUri,
        FocusRexSession: (session, _) =>
        {
            _focusedSessions.Add(session);
            return Task.FromResult(_rexError);
        },
        Clock: _clock);

    [Fact]
    public void A_PR_only_card_is_draggable_and_keeps_its_PR_only_chip()
    {
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42)), Ports);

        Assert.Equal((true, false, true, true, "acme/app#42", "In Review"), (card.IsPrOnly, card.IsPinned, card.IsDraggable, card.ShowMoveMenu, card.Id, card.Column));
        Assert.Equal(Labels.BoardPrOnly, card.Chips[0].Text);
        Assert.Equal(string.Empty, card.PinnedTip);
    }

    [Fact]
    public void A_stored_card_is_draggable_and_keeps_its_own_id()
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", "In Progress", "Rate limit the export", BoardSamples.Pr(40)), Ports);

        Assert.Equal((false, true, "crd_1"), (card.IsPrOnly, card.IsDraggable, card.Id));
        Assert.DoesNotContain(card.Chips, c => string.Equals(c.Text, Labels.BoardPrOnly, StringComparison.Ordinal));
    }

    [Fact]
    public void The_title_and_author_are_cleaned_before_they_are_drawn()
    {
        var pr = BoardSamples.Pr(42, "\u001b[31mUrgent\u001b[0m ‮gnp.exe") with { Author = "sam‮\u0007" };

        var card = new BoardCardViewModel(BoardSamples.PrOnly(pr), Ports);

        Assert.Equal(("Urgent gnp.exe", "acme/app#42 · sam"), (card.Title, card.PrText));
        Assert.DoesNotContain('‮', card.Name);
        Assert.DoesNotContain('\u001b', card.Name);
    }

    [Fact]
    public void A_title_that_is_only_control_characters_falls_back_to_the_PR_name() =>
        Assert.Equal("acme/app#42", new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42, "\u001b[0m‮")), Ports).Title);

    [Theory]
    [InlineData("\u200b")]               // zero-width space
    [InlineData("\u2060\ufeff\u00ad")]   // word joiner, byte order mark, soft hyphen
    [InlineData("\u200d")]               // a joiner with nothing to join
    public void A_title_with_nothing_visible_falls_back_to_the_PR_name(string title) =>
        Assert.Equal("acme/app#42", new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42, title)), Ports).Title);

    [Fact]
    public void A_column_whose_name_has_nothing_visible_gets_a_name_that_can_be_read() =>
        Assert.DoesNotContain("\u200b", new BoardColumnViewModel("\u200b").Name, StringComparison.Ordinal);

    [Fact]
    public async Task The_popover_opens_an_https_link_in_the_browser()
    {
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42)), Ports);

        var opened = await card.OpenLink(Token);

        Assert.Equal((true, true, "https://github.com/acme/app/pull/42"), (card.CanOpenLink, opened, card.LinkText));
        Assert.Equal(["https://github.com/acme/app/pull/42"], _launcher.Opened);
    }

    [Theory]
    [InlineData("http://github.com/acme/app/pull/42")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    [InlineData(null)]
    public async Task A_link_that_is_not_https_is_never_opened(string? url)
    {
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42, url: url)), Ports);

        var opened = await card.OpenLink(Token);

        Assert.Equal((false, false, Labels.BoardNoLink), (card.CanOpenLink, opened, card.LinkText));
        Assert.Empty(_launcher.Opened);
    }

    [Fact]
    public async Task A_link_the_system_refuses_leaves_a_note()
    {
        _launcher.Refuse = true;
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42)), Ports);

        _ = await card.OpenLink(Token);

        Assert.Equal((true, Labels.BoardLinkRefused), (card.HasNote, card.NoteText));
    }

    [Fact]
    public async Task Open_in_Rex_focuses_the_cards_Rex_block()
    {
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42), "blk_42"), Ports);

        await card.OpenInRex(Token);

        Assert.Equal((true, null, "Open in Rex"), (card.CanOpenInRex, card.RexTip, card.OpenInRexText));
        Assert.Equal(["blk_42"], _focused);
        Assert.False(card.HasNote);
    }

    [Fact]
    public async Task Open_in_Rex_on_a_stored_card_focuses_the_Rex_block_of_its_session()
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", "In Progress", "Rate limit the export", BoardSamples.Pr(40), sessions: 1, rexBlocks: ["blk_40"]), Ports);

        await card.OpenInRex(Token);

        Assert.Equal((true, null), (card.CanOpenInRex, card.RexTip));
        Assert.Equal(["blk_40"], _focused);
    }

    [Fact]
    public async Task A_stored_card_with_a_live_session_and_no_Rex_block_opens_the_session_in_Rex()
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", "In Progress", "Rate limit the export", sessions: 1), Ports);

        await card.OpenInRex(Token);

        Assert.Equal((true, null), (card.CanOpenInRex, card.RexTip));
        Assert.Empty(_focused);
        Assert.Equal(["ses_0"], _focusedSessions);
    }

    [Fact]
    public void A_stored_card_with_no_Rex_block_and_no_session_keeps_Open_in_Rex_off()
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", "In Progress", "Rate limit the export"), Ports);

        Assert.Equal((false, Labels.BoardRexOff), (card.CanOpenInRex, card.RexTip));
    }

    [Fact]
    public async Task Open_in_Rex_is_off_with_its_reason_when_no_Rex_block_is_known()
    {
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42)), Ports);

        await card.OpenInRex(Token);

        Assert.Equal((false, Labels.BoardRexOff), (card.CanOpenInRex, card.RexTip));
        Assert.Empty(_focused);
    }

    [Fact]
    public async Task A_refused_Open_in_Rex_shows_the_reason_on_the_card()
    {
        _rexError = new Error("SND-BOARD-005", ErrorKind.Unavailable, "Rex did not answer");
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42), "blk_42"), Ports);

        await card.OpenInRex(Token);

        Assert.StartsWith("Couldn't open it in Rex. ", card.NoteText, StringComparison.Ordinal);
        Assert.Contains("SND-BOARD-005", card.NoteText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_Open_in_Rex_before_the_first_is_answered_does_nothing()
    {
        var answer = new TaskCompletionSource<Error?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42), "blk_42"), Ports with
        {
            FocusRex = (_, _) =>
            {
                calls++;
                return answer.Task;
            },
        });

        var first = card.OpenInRex(Token);
        var second = card.OpenInRex(Token);
        answer.SetResult(null);
        await Task.WhenAll(first, second);
        var doubled = calls;
        await card.OpenInRex(Token);

        Assert.Equal((1, 2), (doubled, calls));   // once answered, it can be pressed again
    }

    [Fact]
    public async Task The_Open_in_Rex_quick_action_and_the_button_ask_once_between_them()
    {
        var answer = new TaskCompletionSource<Error?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42), "blk_42"), Ports with
        {
            FocusRex = (_, _) =>
            {
                calls++;
                return answer.Task;
            },
        });

        var quick = card.ExecuteQuickActionAsync(new BoardCardQuickAction(BoardCardQuickActionKind.OpenInRex, "Open in Rex", "tip"), Token);
        Assert.Equal("Opening Rex...", card.NoteText);
        var button = card.OpenInRex(Token);
        answer.SetResult(null);
        await Task.WhenAll(quick, button);

        Assert.Equal((1, string.Empty), (calls, card.NoteText));
    }

    [Fact]
    public async Task A_second_Open_on_GitHub_before_the_first_is_answered_does_nothing()
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42)), Ports with
        {
            OpenLink = (_, _) =>
            {
                calls++;
                return answer.Task;
            },
        });

        var first = card.OpenLink(Token);
        var second = card.OpenLink(Token);
        answer.SetResult(true);
        _ = await Task.WhenAll(first, second);
        var doubled = calls;
        _ = await card.OpenLink(Token);

        Assert.Equal((1, 2), (doubled, calls));
    }

    [Fact]
    public async Task A_stored_card_exposes_working_Start_Move_HandsOff_and_four_stage_lifecycle_rail()
    {
        var started = 0;
        var moved = new List<string>();
        var handsOffCalls = new List<bool>();
        var card = new BoardCardViewModel(
            BoardSamples.Card("crd_1", "To Do", "Plan the sprint"),
            Ports with
            {
                StartCard = (_, _, _) =>
                {
                    started++;
                    return Task.FromResult<Error?>(null);
                },
                MoveCard = (c, col, _) =>
                {
                    moved.Add(col);
                    c.ApplyColumn(col);
                    return Task.FromResult<Error?>(null);
                },
                SetHandsOff = (c, on, _) =>
                {
                    handsOffCalls.Add(on);
                    c.ApplyHandsOff(on);
                    return Task.FromResult<Error?>(null);
                },
            });

        Assert.Equal(["Todo", "Agent", "PR", "Merged"], card.Stages.Select(static s => s.Label), StringComparer.Ordinal);
        await card.Start(Token);
        await card.MoveTo("In Progress", Token);
        await card.SetHandsOff(on: true, Token);

        Assert.Equal((1, "In Progress", true), (started, card.Column, card.IsHandsOff));
        Assert.Equal(["In Progress"], moved, StringComparer.Ordinal);
        Assert.Equal([true], handsOffCalls);
    }

    [Fact]
    public void PR_diff_stats_and_status_line_render_for_open_and_failing_PRs()
    {
        var openPr = BoardSamples.Pr(42, "Trail page", ci: "pass") with { Additions = 288, Deletions = 14 };
        var failPr = BoardSamples.Pr(44, "Fix CI", ci: "fail") with { Additions = 342, Deletions = 51 };

        var openCard = new BoardCardViewModel(BoardSamples.PrOnly(openPr), Ports);
        var failCard = new BoardCardViewModel(BoardSamples.PrOnly(failPr), Ports);

        Assert.Equal(("+288 -14", "PR #42 open", true, "Review"), (openCard.PrDiffText, openCard.StatusLine, openCard.IsStatusOk, openCard.ReviewText));
        Assert.Equal(("+342 -51", "CI failing · #44", true), (failCard.PrDiffText, failCard.StatusLine, failCard.IsStatusFailed));
    }

    [Fact]
    public void A_cancelled_check_is_named_and_the_card_is_not_red()
    {
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(44, "Fix CI", ci: "cancelled") with { NotRun = "Bash\u202e tests\u001b" }), Ports);

        Assert.Equal(("Bash tests didn't run \u00b7 #44", "Bash tests didn't run", false, false, false, false), (card.StatusLine, card.PrCiLabel, card.IsFailed, card.IsPrBroken, card.IsPrCiOk, card.IsStatusOk));
        var chip = Assert.Single(card.Chips, static c => c.Text.Contains("didn't run", StringComparison.Ordinal));
        Assert.Equal(BoardTone.Neutral, chip.Tone);
        Assert.DoesNotContain(card.Chips, static c => string.Equals(c.Text, "CI failing", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(1, "Agent working \u00b7 1 session", true)]
    [InlineData(0, "1 session", false)]     // linked, but idle or gone
    public void A_card_says_working_only_while_a_linked_session_runs(int working, string line, bool active)
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", "In Progress", "Work", sessions: 1, working: working), Ports);

        Assert.Equal((line, active), (card.StatusLine, card.IsActive));
    }

    [Theory]
    [InlineData("fail", false, "none", 0, true, false, false)]      // a failing check
    [InlineData("pass", true, "none", 0, true, false, false)]       // a conflict
    [InlineData("pass", false, "waiting", 1, false, true, false)]   // a review asked for, even with a session
    [InlineData("pass", false, "changes_requested", 0, false, true, false)]
    [InlineData("running", false, "none", 1, false, false, true)]   // a session at work
    [InlineData("pass", false, "approved", 0, false, false, false)] // nothing to say
    public void The_border_follows_the_cards_state(string ci, bool conflict, string review, int sessions, bool failed, bool waiting, bool active)
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", "In Progress", "Work", BoardSamples.Pr(40, ci: ci, conflict: conflict, review: review), sessions: sessions), Ports);

        Assert.Equal((failed, waiting, active), (card.IsFailed, card.IsWaiting, card.IsActive));
    }

    [Theory]
    [InlineData("ready_merge", "Ready to merge", "Ok")]
    [InlineData("review_waiting", "Review waiting", "Stale")]
    [InlineData("ci_failing_idle", "CI failing", "Down")]
    [InlineData("conflicts_idle", "Conflicts", "Warning")]
    [InlineData("stale_idle", "Stale > 24h", "Stale")]
    [InlineData("a_new_bucket", "a_new_bucket", "Warning")]   // a word this build doesn't know shows as itself
    public void Each_radar_bucket_has_its_words_and_an_icon(string radar, string label, string glyph)
    {
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42, radar: radar)), Ports);

        var chip = Assert.Single(card.Chips, c => c.HasGlyph);
        Assert.Equal((label, glyph, true), (chip.Text, chip.Glyph.ToString(), card.IsLeftBehind));
    }

    [Fact]
    public void A_hands_off_card_is_not_left_behind_whatever_its_PR_says()
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_2", "Backlog", "Old spike", BoardSamples.Pr(41, radar: "ci_failing_idle", ci: "fail"), handsOff: true), Ports);

        Assert.Equal((true, false), (card.IsHandsOff, card.IsLeftBehind));
        Assert.Contains(card.Chips, c => string.Equals(c.Text, Labels.BoardHandsOffTag, StringComparison.Ordinal));
    }

    [Fact]
    public void The_cards_name_reads_its_title_PR_and_states_in_words()
    {
        var card = new BoardCardViewModel(BoardSamples.PrOnly(BoardSamples.Pr(42, radar: "ready_merge", review: "approved"), "blk_42"), Ports);

        Assert.Equal("Fix the login timeout, acme/app#42 · sam, PR only, Ready to merge, Approved, CI passing, 1 session", card.Name);
    }

    [Theory]
    [InlineData("claude-code", "Claude Code", "running", true, false, "Running", false)]
    [InlineData("antigravity", "Antigravity", "asking", false, true, "Waiting", false)]
    [InlineData("codex", "Codex", "running", true, false, "Running", true)]
    [InlineData("cursor", "Cursor", "idle", false, false, "Idle", false)]
    public async Task A_live_session_card_shows_provider_state_rex_focus_and_tmux_peek_only_when_backed(
        string provider, string label, string state, bool active, bool waiting, string badge, bool tmux)
    {
        const string realBlock = "block:01a285c6-dc87-7b00-937d-435834b3d14d";
        var card = new BoardCardViewModel(
            new BoardSessionOnlyCardView(
                $"sess:{provider}/s1", "In Progress", "census input capped at 100", "FRN-8943", provider, state, [$"{provider}/s1"], [realBlock], tmux, "frn-8943-cap"),
            Ports);

        await card.OpenInRex(Token);

        Assert.Equal((true, true, false, label, active, waiting, tmux, Labels.BoardSessionPinnedTip), (card.IsSessionOnly, card.IsPinned, card.IsDraggable, card.ProviderLabel, card.IsActive, card.IsWaiting, card.CanPeek, card.PinnedTip));
        Assert.Equal(("FRN-8943", "frn-8943-cap", true, realBlock), (card.IssueKey, card.BranchText, card.CanOpenInRex, card.RexBlock));
        Assert.Equal([badge, label], card.Chips.Select(static c => c.Text), StringComparer.Ordinal);
        Assert.Equal([realBlock], _focused);
    }

    [Fact]
    public void A_done_card_never_draws_as_failed()
    {
        var card = new BoardCardViewModel(
            BoardSamples.Card("crd_1", "Done", "Build", BoardSamples.Pr(40, ci: "fail", conflict: true)) with
            {
                LatestRun = new BoardCardRunSummaryView("stage-in-progress-build@1:2", "stage-in-progress-build", "failed", "SND-LAUNCH-016: fs-deny", BoardSamples.Noon, BoardSamples.Noon),
            },
            Ports);

        Assert.Equal((false, false, false, false), (card.IsFailed, card.IsRunChipFailed, card.IsStatusFailed, card.IsWaiting));
        Assert.Equal("Done", card.DetailAgentStatus);   // its PR is still open
        Assert.DoesNotContain(card.Chips, static c => c.Tone is BoardTone.Error or BoardTone.Waiting);
        Assert.Equal(card.RunChipLabel, card.LatestRunText);
        Assert.Equal((true, false), (card.HasStopReason, card.HasCardStopReason));
    }

    [Fact]
    public void A_done_card_says_stopped_for_a_run_from_before_and_failed_for_one_done_started()
    {
        var served = BoardSamples.Card("crd_1", "Done", "Build", BoardSamples.Pr(40, ci: "fail", radar: "ci_failing_idle"));
        var card = new BoardCardViewModel(
            served with
            {
                Card = served.Card with { Priority = "Urgent" },
                LatestRun = new BoardCardRunSummaryView(
                    "stage-build@1:2", "stage-build", "failed", "SND-LAUNCH-016: fs-deny", BoardSamples.Noon, BoardSamples.Noon,
                    Steps: [new BoardCardRunStepView("build", "Build", "failed", BoardSamples.Noon, BoardSamples.Noon.AddMinutes(2), 120)],
                    BeforeDone: true),
            },
            Ports);

        Assert.Equal(("\u25cb Stopped stage-build", "CI failing", false, true), (card.RunChipLabel, card.PrCiLabel, card.IsPrCiOk, card.IsLeftBehind));   // the PR is still open
        Assert.DoesNotContain("fail", card.Name, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(card.Chips, static c => c.Tone is BoardTone.Error or BoardTone.Waiting);
        Assert.Contains(card.Chips, static c => string.Equals(c.Text, "urgent", StringComparison.Ordinal));
        Assert.False(Assert.Single(card.RunSteps).IsFailed);

        card.Update(served with { LatestRun = new BoardCardRunSummaryView("stage-done-gate@1:1", "stage-done-gate", "failed", "boom", BoardSamples.Noon, BoardSamples.Noon) });

        Assert.Equal(("\u2715 Failed stage-done-gate", false, false), (card.RunChipLabel, card.IsRunChipFailed, card.IsFailed));   // the word, without the red
        Assert.Contains("Failed stage-done-gate", card.Name, StringComparison.Ordinal);

        card.ApplyColumn("In Progress");   // back in work, the same facts are failures again

        Assert.Equal((true, true), (card.IsRunChipFailed, card.IsFailed));
    }

    [Fact]
    public void A_done_card_still_shows_a_question_its_live_session_asks()
    {
        var card = new BoardCardViewModel(
            BoardSamples.Card("crd_1", "Done", "Build") with
            {
                LatestRun = new BoardCardRunSummaryView("stage-in-progress-build@1:2", "stage-in-progress-build", "waiting", Error: null, BoardSamples.Noon)
                {
                    LaunchSession = "claude-code/sess-1",
                    WaitingQuestion = "Ship it?",
                },
            },
            Ports);

        Assert.Equal((true, true, false), (card.IsWaiting, card.IsRunChipWaiting, card.HasCardStopReason));
        Assert.Equal("Waiting for you: Ship it?", card.StatusLine);
    }

    [Theory]
    [InlineData("waiting", "succeeded")]
    [InlineData("changes_requested", "succeeded")]
    [InlineData("approved", "waiting")]
    public void A_done_card_is_never_amber_for_its_PR_or_run(string review, string runStatus)
    {
        var card = new BoardCardViewModel(
            BoardSamples.Card("crd_1", "Done", "Build", BoardSamples.Pr(40, review: review)) with
            {
                LatestRun = new BoardCardRunSummaryView("stage-in-progress-build@1:2", "stage-in-progress-build", runStatus, Error: null, BoardSamples.Noon),
            },
            Ports);

        Assert.Equal((false, false, false, false), (card.IsWaiting, card.IsStatusWaiting, card.IsRunChipWaiting, card.HasCardStopReason));
    }

    [Fact]
    public void Latest_workflow_run_status_renders_running_needs_you_failed_and_succeeded_states_and_changes_board_signature()
    {
        var running = new BoardCardViewModel(
            BoardSamples.Card("crd_1", "To Do", "Spec") with
            {
                LatestRun = new BoardCardRunSummaryView("stage-todo-design@1:1", "stage-todo-design", "running", Error: null, BoardSamples.Noon),
            },
            Ports);
        Assert.Equal((true, true, false, false, false, true, "⚡ Running stage-todo-design…"), (running.HasLatestRun, running.IsRunChipRunning, running.IsRunChipWaiting, running.IsRunChipFailed, running.IsRunChipSucceeded, running.IsActive, running.LatestRunText));

        var waiting = new BoardCardViewModel(
            BoardSamples.Card("crd_1", "To Do", "Spec") with
            {
                Decisions = ["need:wf:1"],
                LatestRun = new BoardCardRunSummaryView("stage-todo-design@1:1", "stage-todo-design", "running", Error: null, BoardSamples.Noon),
            },
            Ports);
        Assert.Equal((true, true, false, true, "⏳ Needs you · stage-todo-design"), (waiting.HasLatestRun, waiting.IsRunChipWaiting, waiting.IsRunChipRunning, waiting.IsWaiting, waiting.LatestRunText));

        var failed = new BoardCardViewModel(
            BoardSamples.Card("crd_1", "In Progress", "Build") with
            {
                LatestRun = new BoardCardRunSummaryView("stage-in-progress-build@1:2", "stage-in-progress-build", "failed", "SND-LAUNCH-016: fs-deny: getcwd failed\nsecond line", BoardSamples.Noon, BoardSamples.Noon),
            },
            Ports);
        Assert.Equal((true, true, true, "✕ Failed stage-in-progress-build: SND-LAUNCH-016: fs-deny: getcwd failed"), (failed.HasLatestRun, failed.IsRunChipFailed, failed.IsFailed, failed.LatestRunText));
        Assert.Contains("SND-LAUNCH-016: fs-deny: getcwd failed", failed.LatestRunTooltip, StringComparison.Ordinal);
        Assert.True(failed.HasStopReason);

        var succeeded = new BoardCardViewModel(
            BoardSamples.Card("crd_1", "In Progress", "Build") with
            {
                LatestRun = new BoardCardRunSummaryView("stage-in-progress-build@1:3", "stage-in-progress-build", "succeeded", Error: null, BoardSamples.Noon, BoardSamples.Noon),
            },
            Ports);
        Assert.Equal((true, true, false, "✓ stage-in-progress-build"), (succeeded.HasLatestRun, succeeded.IsRunChipSucceeded, succeeded.IsFailed, succeeded.LatestRunText));

        var baseBoard = BoardSamples.Board([BoardSamples.Card("crd_1", "To Do", "Spec")], [], leftBehind: 0, BoardSamples.Github);
        var withRun = BoardSamples.Board([BoardSamples.Card("crd_1", "To Do", "Spec") with { LatestRun = new BoardCardRunSummaryView("stage-todo-design@1:1", "stage-todo-design", "running") }], [], leftBehind: 0, BoardSamples.Github);
        Assert.NotEqual(BoardSignature.Of(baseBoard), BoardSignature.Of(withRun), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("column-skill", "1 of 1: review", "review", false)]
    [InlineData("column-skill", "1 of 1: review - done", "review - done", false)]
    [InlineData("column-skill", "1 of 1: review - blocked", "review - blocked", true)]
    [InlineData("column-skill", "1 of 1: review - needs your answer", "review - needs your answer", true)]
    [InlineData("column-skill", "1 of 2: rootCause", "1 of 2: rootCause", false)]
    [InlineData("skill-not-sent", "1 of 1: not sent", "1 of 1: not sent", true)]
    public void A_column_skills_line_asks_for_the_person_only_when_it_is_stuck(string reason, string served, string shown, bool waits)
    {
        var plain = BoardSamples.Card("crd_1", "In Progress", "Plan the route");

        var card = new BoardCardViewModel(plain with { Card = plain.Card with { AutoMove = new BoardCardAutoMoveView(reason, served) } }, Ports);

        Assert.Equal((shown, waits), (card.AutoMoveNote, card.AutoMoveWaits));
    }

    [Fact]
    public void A_refused_column_skill_says_why_on_the_card()
    {
        const string Why = "The column's skill was not sent. Claude Code loads no skill 'review'. Then move the card out of the column and back.";
        var plain = BoardSamples.Card("crd_1", "In Progress", "Plan the route");
        var refused = plain with { Card = plain.Card with { AutoMove = new BoardCardAutoMoveView("skill-not-sent", Why) } };

        var card = new BoardCardViewModel(refused, Ports);

        Assert.Equal((true, Why), (card.HasAutoMoveNote, card.AutoMoveNote));
    }

    [Fact]
    public void Why_auto_move_left_the_card_shows_on_it_and_goes_with_the_next_answer_without_it()
    {
        const string Why = "Auto-move stopped: this card already went through To Do on its own since a person last moved it. Move it by hand to start again.";
        var plain = BoardSamples.Card("crd_1", "To Do", "Spec");
        var stopped = plain with { Card = plain.Card with { AutoMove = new BoardCardAutoMoveView("chain-stopped", Why) } };

        var card = new BoardCardViewModel(stopped, Ports);
        Assert.Equal((true, Why), (card.HasAutoMoveNote, card.AutoMoveNote));
        Assert.Contains(Why, card.Name, StringComparison.Ordinal);

        card.Update(plain);
        Assert.Equal((false, string.Empty), (card.HasAutoMoveNote, card.AutoMoveNote));
        Assert.NotEqual(
            BoardSignature.Of(BoardSamples.Board([plain], [], leftBehind: 0, BoardSamples.Github)),
            BoardSignature.Of(BoardSamples.Board([stopped], [], leftBehind: 0, BoardSamples.Github)),
            StringComparer.Ordinal);
    }
}
