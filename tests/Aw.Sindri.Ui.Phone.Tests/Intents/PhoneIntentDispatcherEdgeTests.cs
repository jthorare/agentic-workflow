using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Intents;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Intents;

/// <summary>Edge-case and guard regression tests for <see cref="PhoneIntentDispatcher"/> across boards, reviews, Needs You, and Mate.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneIntentDispatcherEdgeTests
{
    [Fact]
    public async Task AddBoardCard_fails_closed_on_bindings_error_explicit_handsOff_false_and_skill_rules()
    {
        var (rig, runner, boards, dispatcher) = await SetupDispatcherAsync();
        using var ownedRunner = runner;
        var ct = TestContext.Current.CancellationToken;
        rig.Sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_auto","name":"Ship","columns":["Backlog","Build"],"autoMove":true}]}""");

        rig.Sindri.On("GET /sindri/boards/brd_auto/bindings", """{"error":"board not found"}""", HttpStatusCode.NotFound);
        var errResp = await dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "T1" }, ct);
        Assert.False(errResp.Ok);
        Assert.False(boards.TryGet(PhoneRig.Studio.Id.Value, out _));
        Assert.DoesNotContain("POST /sindri/board-cards", rig.Sindri.Calls, StringComparer.Ordinal);

        rig.Sindri.On("GET /sindri/boards/brd_auto/bindings", """{"board":"brd_auto","autoMove":true,"bindings":[]}""");
        var noHandsOff = await dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "T2", HandsOff = false }, ct);
        Assert.True(noHandsOff.Ok && noHandsOff.RequiresForeground);
        Assert.Equal("board_automation", noHandsOff.ForegroundReason);
        Assert.DoesNotContain("POST /sindri/board-cards", rig.Sindri.Calls, StringComparer.Ordinal);

        rig.Sindri.On("GET /sindri/boards/brd_auto/bindings", """{"board":"brd_auto","autoMove":false,"bindings":[],"skillRules":[{"id":"sk_1","board":"brd_auto","column":"Backlog","event":"card_entered","actionName":null,"filter":null,"workflow":"triage","workflowRevision":1,"specHash":null,"repo":null,"inputMap":null,"outcomeDestination":null,"paused":false,"disabled":false,"revision":1,"updatedAt":"2026-01-01T00:00:00Z"}]}""");
        var skillBound = await dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "T3" }, ct);
        Assert.True(skillBound.Ok && skillBound.RequiresForeground);
        Assert.DoesNotContain("POST /sindri/board-cards", rig.Sindri.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task AddBoardCard_refreshes_stale_cache_default_column_and_normalizes_whitespace_column()
    {
        var (rig, runner, boards, dispatcher) = await SetupDispatcherAsync();
        using var ownedRunner = runner;
        var ct = TestContext.Current.CancellationToken;
        boards.Update(PhoneRig.Studio.Id.Value, [new BoardSummary("brd_1", "Ship", AutoMove: false, DefaultColumn: "Inbox")]);

        rig.Sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_1","name":"Ship","columns":["Build","Done"],"autoMove":false}]}""");
        rig.Sindri.On("GET /sindri/boards/brd_1/bindings", """{"board":"brd_1","autoMove":false,"bindings":[{"id":"bnd_1","board":"brd_1","column":"Build","event":"card_entered","actionName":null,"filter":null,"workflow":"ship","workflowRevision":1,"specHash":null,"repo":null,"inputMap":null,"outcomeDestination":null,"paused":false,"disabled":false,"revision":1,"updatedAt":"2026-01-01T00:00:00Z"}]}""");
        var staleBlocked = await dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "Fix auth" }, ct);
        Assert.True(staleBlocked.Ok && staleBlocked.RequiresForeground);
        Assert.DoesNotContain("POST /sindri/board-cards", rig.Sindri.Calls, StringComparer.Ordinal);

        rig.Sindri.On("GET /sindri/boards/brd_1/bindings", """{"board":"brd_1","autoMove":false,"bindings":[]}""");
        rig.Sindri.On("POST /sindri/board-cards", """{"card":{"id":"crd_2","column":"Build","title":"Fix auth","handsOff":false,"version":1},"changed":true}""");
        var normalized = await dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "Fix auth", Column = "   " }, ct);
        Assert.True(normalized.Ok);
        using var doc = JsonDocument.Parse(rig.Sindri.Sent[^1]);
        Assert.Equal("Build", doc.RootElement.GetProperty("column").GetString());
    }

    [Fact]
    public async Task AddBoardCard_compensates_or_reports_foreground_when_SetBoardCardHandsOff_fails()
    {
        var (rig, runner, _, dispatcher) = await SetupDispatcherAsync();
        using var ownedRunner = runner;
        var ct = TestContext.Current.CancellationToken;
        rig.Sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_auto","name":"Ship","columns":["Backlog"],"autoMove":true}]}""");
        rig.Sindri.On("GET /sindri/boards/brd_auto/bindings", """{"board":"brd_auto","autoMove":true,"bindings":[]}""");
        rig.Sindri.On("POST /sindri/board-cards", """{"card":{"id":"crd_42","column":"Backlog","title":"Task","handsOff":false,"version":1},"changed":true}""");
        rig.Sindri.On("POST /sindri/board-cards/hands-off", """{"error":"hands-off boom"}""", HttpStatusCode.InternalServerError);

        rig.Sindri.On("POST /sindri/board-cards/archive", """{"card":{"id":"crd_42","column":"Backlog","title":"Task","handsOff":false,"version":2},"changed":true}""");
        var rolledBack = await dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "Task" }, ct);
        Assert.False(rolledBack.Ok);
        Assert.Contains("POST /sindri/board-cards/archive", rig.Sindri.Calls, StringComparer.Ordinal);

        rig.Sindri.On("POST /sindri/board-cards/archive", """{"error":"archive boom"}""", HttpStatusCode.InternalServerError);
        var unrecovered = await dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "Task" }, ct);
        Assert.True(unrecovered.Ok && unrecovered.RequiresForeground);
        Assert.Equal("hands_off_failed", unrecovered.ForegroundReason);
        Assert.Equal("crd_42", unrecovered.TargetId);
    }

    [Fact]
    public async Task AddBoardCard_reports_foreground_on_null_card_or_cancelled_SetBoardCardHandsOff()
    {
        var (rig, runner, _, dispatcher) = await SetupDispatcherAsync();
        using var ownedRunner = runner;
        var ct = TestContext.Current.CancellationToken;
        rig.Sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_auto","name":"Ship","columns":["Backlog"],"autoMove":true}]}""");
        rig.Sindri.On("GET /sindri/boards/brd_auto/bindings", """{"board":"brd_auto","autoMove":true,"bindings":[]}""");

        rig.Sindri.On("POST /sindri/board-cards", """{"card":null,"changed":true}""");
        var unconfirmed = await dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "Null card" }, ct);
        Assert.True(unconfirmed.Ok && unconfirmed.RequiresForeground);
        Assert.Equal("hands_off_unconfirmed", unconfirmed.ForegroundReason);
        Assert.Equal("brd_auto", unconfirmed.TargetId);

        rig.Sindri.On("POST /sindri/board-cards", """{"card":{"id":"crd_77","column":"Backlog","title":"Slow hands-off","handsOff":false,"version":1},"changed":true}""");
        rig.Sindri.On("POST /sindri/board-cards/hands-off", """{"card":{"id":"crd_77","column":"Backlog","title":"Slow hands-off","handsOff":true,"version":2},"changed":true}""");
        rig.Sindri.On("POST /sindri/board-cards/archive", """{"error":"archive boom"}""", HttpStatusCode.InternalServerError);
        _ = rig.Sindri.Hold("POST /sindri/board-cards/hands-off");

        var pending = dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "Slow hands-off" }, ct);
        await rig.Until(() => rig.Sindri.Calls.Contains("POST /sindri/board-cards/hands-off", StringComparer.Ordinal));
        rig.Clock.Advance(TimeSpan.FromSeconds(16));
        var cancelledHandsOff = await pending;
        Assert.True(cancelledHandsOff.Ok && cancelledHandsOff.RequiresForeground);
        Assert.Equal("hands_off_failed", cancelledHandsOff.ForegroundReason);
        Assert.Equal("crd_77", cancelledHandsOff.TargetId);
        Assert.Contains("POST /sindri/board-cards/archive", rig.Sindri.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task AddBoardCard_cancelled_hands_off_archives_cleanly_or_times_out_after_2s_grace()
    {
        var (rig, runner, _, dispatcher) = await SetupDispatcherAsync();
        using var ownedRunner = runner;
        var ct = TestContext.Current.CancellationToken;
        rig.Sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_auto","name":"Ship","columns":["Backlog"],"autoMove":true}]}""");
        rig.Sindri.On("GET /sindri/boards/brd_auto/bindings", """{"board":"brd_auto","autoMove":true,"bindings":[]}""");
        rig.Sindri.On("POST /sindri/board-cards", """{"card":{"id":"crd_78","column":"Backlog","title":"Slow","handsOff":false,"version":1},"changed":true}""");
        rig.Sindri.On("POST /sindri/board-cards/hands-off", """{"card":{"id":"crd_78","column":"Backlog","title":"Slow","handsOff":true,"version":2},"changed":true}""");
        rig.Sindri.On("POST /sindri/board-cards/archive", """{"card":{"id":"crd_78","column":"Backlog","title":"Slow","handsOff":false,"version":2},"changed":true}""");

        _ = rig.Sindri.Hold("POST /sindri/board-cards/hands-off");
        var rolledBackCall = dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "Slow" }, ct);
        await rig.Until(() => rig.Sindri.Calls.Contains("POST /sindri/board-cards/hands-off", StringComparer.Ordinal));
        rig.Clock.Advance(TimeSpan.FromSeconds(16));
        var rolledBack = await rolledBackCall;
        Assert.False(rolledBack.Ok);
        Assert.Equal("AW-INTENT-007", rolledBack.ErrorCode);

        rig.Sindri.Calls.Clear();
        _ = rig.Sindri.Hold("POST /sindri/board-cards/hands-off");
        _ = rig.Sindri.Hold("POST /sindri/board-cards/archive");
        var hungArchiveCall = dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "Slow" }, ct);
        await rig.Until(() => rig.Sindri.Calls.Contains("POST /sindri/board-cards/hands-off", StringComparer.Ordinal));
        rig.Clock.Advance(TimeSpan.FromSeconds(16));
        await rig.Until(() => rig.Sindri.Calls.Contains("POST /sindri/board-cards/archive", StringComparer.Ordinal));
        rig.Clock.Advance(TimeSpan.FromSeconds(3));
        var timedOutArchive = await hungArchiveCall;
        Assert.True(timedOutArchive.Ok && timedOutArchive.RequiresForeground);
        Assert.Equal("hands_off_failed", timedOutArchive.ForegroundReason);
        Assert.Equal("crd_78", timedOutArchive.TargetId);
    }

    [Fact]
    public async Task CheckReviews_prompts_foreground_when_GitHub_is_disconnected_and_formats_waiting_PRs()
    {
        var (rig, runner, _, dispatcher) = await SetupDispatcherAsync();
        using var ownedRunner = runner;
        var ct = TestContext.Current.CancellationToken;

        rig.Sindri.On("GET /sindri/reviews", """{"login":null,"loginPrompt":null,"notice":null,"freshness":[],"stale":null,"library":{"state":"empty","docs":0,"withErrors":0,"unreadableRoots":0,"text":""},"waitingCount":0,"groups":[],"empty":null,"connect":{"code":"SND-REVIEW-008","action":"connect","text":"Connect GitHub","connection":null}}""");
        var setup = await dispatcher.DispatchAsync(new IntentRequest("CheckReviews"), ct);
        Assert.True(setup.Ok && setup.RequiresForeground);
        Assert.Equal("reviews_setup", setup.ForegroundReason);
        Assert.Equal("reviews", setup.TargetTab);

        rig.Sindri.On("GET /sindri/reviews", """{"login":"joi","loginPrompt":null,"notice":null,"freshness":[],"stale":null,"library":{"state":"ready","docs":1,"withErrors":0,"unreadableRoots":0,"text":""},"waitingCount":1,"groups":[{"kind":"waiting","title":"Waiting on you","sections":[{"by":"repo","id":null,"name":"demo/app","rows":[{"repo":"demo/app","number":42,"title":"Fix cache race","author":"alex","draft":false,"openedAt":"2026-01-01T00:00:00Z","lastActivity":"2026-01-01T00:00:00Z","waiting":"requested","waitingText":"review requested","newCommits":null,"ci":"pass","requiredOpen":null,"requiredText":null,"claimsDoc":false,"href":"/reviews/demo/app/42"}]}]}],"empty":null,"connect":null}""");
        var waiting = await dispatcher.DispatchAsync(new IntentRequest("CheckReviews"), ct);
        Assert.True(waiting.Ok && !waiting.RequiresForeground);
        Assert.Contains("1 PR waiting for review: Fix cache race.", waiting.Spoken, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnswerNeedsYou_handles_blank_choice_no_duplicate_note_and_single_field_workflow_question()
    {
        var (rig, runner, _, dispatcher) = await SetupDispatcherAsync();
        using var ownedRunner = runner;
        var ct = TestContext.Current.CancellationToken;

        Waits.Decisions(rig.Sindri, risky: false, "DEC-10");
        var blankChoice = await dispatcher.DispatchAsync(new IntentRequest("AnswerNeedsYou") { RowId = "decision:DEC-10", Choice = "  ", Text = "Approve" }, ct);
        Assert.True(blankChoice.Ok);
        using (var doc = JsonDocument.Parse(rig.Sindri.Sent[^1]))
        {
            Assert.Equal("accept", doc.RootElement.GetProperty("choice").GetString());
            Assert.True(!doc.RootElement.TryGetProperty("note", out var noteEl) || noteEl.ValueKind == JsonValueKind.Null);
        }

        rig.Sindri.On(Waits.Rows, """{"rows":[{"id":"question:ship@1:0:ask1","kind":"question","label":"question","subject":null,"item":null,"title":"Pick target env","reason":"r","repo":"demo","urgency":"pulse","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":"Answer","actions":["Answer"],"cli":"x","highRisk":false,"choices":["staging","prod"],"takesText":true,"ask":3}],"empty":null,"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}}""");
        rig.Sindri.On("POST /sindri/workflow-runs/ship%401%3A0/nodes/ask1/answer", """{"run":"ship@1:0","node":"ask1","answer":"staging","answeredBy":"phone"}""");
        var answered = await dispatcher.DispatchAsync(new IntentRequest("AnswerNeedsYou") { RowId = "question:ship@1:0:ask1", Choice = "staging", Text = "ignored when choice set" }, ct);
        Assert.True(answered.Ok);
        using var qdoc = JsonDocument.Parse(rig.Sindri.Sent[^1]);
        Assert.Equal("staging", qdoc.RootElement.GetProperty("choice").GetString());
        Assert.True(!qdoc.RootElement.TryGetProperty("text", out var textEl) || textEl.ValueKind == JsonValueKind.Null);
        Assert.Equal(3, qdoc.RootElement.GetProperty("ask").GetInt64());
    }

    [Fact]
    public async Task CheckBoardStatus_lists_boards_disambiguates_and_TellMate_reports_stopped_mate()
    {
        var (rig, runner, _, dispatcher) = await SetupDispatcherAsync();
        using var ownedRunner = runner;
        var ct = TestContext.Current.CancellationToken;
        rig.Sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_1","name":"Ship Web","columns":["Todo"],"autoMove":false},{"id":"brd_2","name":"Ship iOS","columns":["Todo"],"autoMove":false}]}""");

        var list = await dispatcher.DispatchAsync(new IntentRequest("CheckBoardStatus"), ct);
        Assert.True(list.Ok);
        Assert.Contains("2 boards: Ship Web, Ship iOS.", list.Spoken, StringComparison.Ordinal);

        var ambiguous = await dispatcher.DispatchAsync(new IntentRequest("CheckBoardStatus") { Board = "Ship" }, ct);
        Assert.True(ambiguous.Ok && ambiguous.Ambiguous);
        Assert.Equal(["Ship Web", "Ship iOS"], ambiguous.Choices);

        dispatcher.AllowUnlockedHeadlessMate = true;
        rig.Sindri.On("GET /sindri/mate/messages", """{"conversation":null,"state":"stopped","messages":[]}""");
        var stopped = await dispatcher.DispatchAsync(new IntentRequest("TellMate") { Text = "Status?" }, ct);
        Assert.True(stopped.Ok && stopped.RequiresForeground);
        Assert.Equal("mate_stopped", stopped.ForegroundReason);
    }

    private static async Task<(PhoneRig Rig, PhoneIntentRunner Runner, BoardCache Boards, PhoneIntentDispatcher Dispatcher)> SetupDispatcherAsync()
    {
        var saved = new SavedComputer(PhoneRig.Studio, HasKey: true, LastConnected: KnownInstants.Epoch);
        var rig = new PhoneRig(saved) { KeepTrying = false };
        await rig.Paired(PhoneRig.Studio);
        var book = new PhoneBook(rig.Store);
        var boards = new BoardCache();
        var runner = new PhoneIntentRunner(rig.Ports(), book);
        var dispatcher = new PhoneIntentDispatcher(runner, book, boards, new IntentSpokenFormatter(), rig.Clock);
        return (rig, runner, boards, dispatcher);
    }
}
