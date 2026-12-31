using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Intents;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Intents;

/// <summary>Tests for <see cref="PhoneIntentDispatcher"/> verifying live HighRisk, LockOn, autoMove/binding guards, multi-computer targeting, and D5 spoken responses.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneIntentDispatcherTests
{
    [Fact]
    public async Task PhoneIntentDispatcher_checks_live_HighRisk_and_enforces_LockOn_and_autoMove_guards()
    {
        var studio = new SavedComputer(PhoneRig.Studio, HasKey: true, LastConnected: KnownInstants.Epoch.AddMinutes(5));
        var work = new SavedComputer(PhoneRig.Work, HasKey: true, LastConnected: KnownInstants.Epoch);
        var rig = new PhoneRig(studio, work) { KeepTrying = false };
        await rig.Paired(PhoneRig.Studio);

        var book = new PhoneBook(rig.Store);
        using var runner = new PhoneIntentRunner(rig.Ports(), book);
        var dispatcher = new PhoneIntentDispatcher(runner, book, new BoardCache(), new IntentSpokenFormatter(), rig.Clock);
        var ct = TestContext.Current.CancellationToken;

        await AssertLiveHighRiskGuardAsync(rig, dispatcher, ct);
        await AssertForegroundAndLockOnGuardsAsync(rig, book, dispatcher, ct);
        await AssertBoardAutomationAndCacheAsync(rig, dispatcher, ct);
        await AssertReviewsAndUtf8DispatchAsync(rig, dispatcher, ct);
    }

    private static async Task AssertLiveHighRiskGuardAsync(PhoneRig rig, PhoneIntentDispatcher dispatcher, CancellationToken ct)
    {
        Waits.Decisions(rig.Sindri, risky: true, "DEC-1");
        var highRisk = await dispatcher.DispatchAsync(new IntentRequest("AnswerNeedsYou") { RowId = "decision:DEC-1", Choice = "Approve" }, ct);
        Assert.True(highRisk.Ok && highRisk.RequiresForeground);
        Assert.Equal("high_risk", highRisk.ForegroundReason);
        Assert.Equal("needs_you", highRisk.TargetTab);
        Assert.DoesNotContain(rig.Sindri.Calls, static c => c.StartsWith("POST /sindri/decisions/", StringComparison.Ordinal));

        rig.Sindri.On(Waits.Rows, """{"rows":[{"id":"decision:DEC-2","kind":"decision","label":"decision","subject":{"kind":"decision","id":"DEC-2"},"item":null,"title":"Risk unknown","reason":"r","repo":"demo","urgency":"pulse","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":null,"primaryAction":"Decide","actions":["Decide"],"cli":"x","highRisk":null}],"empty":null,"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}}""");
        var nullRisk = await dispatcher.DispatchAsync(new IntentRequest("AnswerNeedsYou") { RowId = "decision:DEC-2", Choice = "Approve" }, ct);
        Assert.True(nullRisk.RequiresForeground);
        Assert.Equal("high_risk", nullRisk.ForegroundReason);

        Waits.Decisions(rig.Sindri, risky: false, "DEC-3");
        var lowRisk = await dispatcher.DispatchAsync(new IntentRequest("AnswerNeedsYou") { RowId = "decision:DEC-3", Choice = "Approve" }, ct);
        Assert.True(lowRisk.Ok && !lowRisk.RequiresForeground);
        Assert.Contains("POST /sindri/decisions/DEC-3", rig.Sindri.Calls, StringComparer.Ordinal);
    }

    private static async Task AssertForegroundAndLockOnGuardsAsync(PhoneRig rig, PhoneBook book, PhoneIntentDispatcher dispatcher, CancellationToken ct)
    {
        var startAgent = await dispatcher.DispatchAsync(new IntentRequest("StartAgent"), ct);
        Assert.True(startAgent.RequiresForeground);
        Assert.Equal("start_agent", startAgent.ForegroundReason);

        var openApp = await dispatcher.DispatchAsync(new IntentRequest("OpenSindri") { Tab = "reviews" }, ct);
        Assert.True(openApp.RequiresForeground);
        Assert.Equal("reviews", openApp.TargetTab);

        Assert.True(book.Data.LockOn);
        var jsonBypass = Encoding.UTF8.GetBytes("""{"intent":"TellMate","text":"Check CI","allowUnlockedMate":true}""");
        var lockedMate = IntentBridgeMarshaling.DecodeResponse(await dispatcher.DispatchUtf8Async(jsonBypass, ct)).Value;
        Assert.True(lockedMate.Ok && lockedMate.RequiresForeground);
        Assert.Equal("lock_on", lockedMate.ForegroundReason);
        Assert.DoesNotContain("POST /sindri/mate/messages", rig.Sindri.Calls, StringComparer.Ordinal);

        rig.Sindri.On("GET /sindri/mate/messages", """{"conversation":"conv-1","state":"idle","messages":[]}""");
        rig.Sindri.On("POST /sindri/mate/messages", """{"id":"m1","outcome":"delivered"}""");
        dispatcher.AllowUnlockedHeadlessMate = true;
        var sentMate = await dispatcher.DispatchAsync(new IntentRequest("TellMate") { Text = "Check CI" }, ct);
        Assert.True(sentMate.Ok && !sentMate.RequiresForeground);
        Assert.Contains("POST /sindri/mate/messages", rig.Sindri.Calls, StringComparer.Ordinal);
    }

    private static async Task AssertBoardAutomationAndCacheAsync(PhoneRig rig, PhoneIntentDispatcher dispatcher, CancellationToken ct)
    {
        rig.Sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_auto","name":"Ship","columns":["Backlog","Build"],"autoMove":true},{"id":"brd_manual","name":"Notes","columns":["Todo"],"autoMove":false}]}""");
        rig.Sindri.On("GET /sindri/boards/brd_auto/bindings", """{"board":"brd_auto","autoMove":true,"bindings":[{"id":"bnd_1","board":"brd_auto","column":"Backlog","event":"card_entered","actionName":null,"filter":null,"workflow":"ship-v1","workflowRevision":1,"specHash":null,"repo":null,"inputMap":null,"outcomeDestination":null,"paused":false,"disabled":false,"revision":1,"updatedAt":"2026-01-01T00:00:00Z"}]}""");
        var boundAdd = await dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "Hotfix login" }, ct);
        Assert.True(boundAdd.Ok && boundAdd.RequiresForeground);
        Assert.Equal("board_automation", boundAdd.ForegroundReason);
        Assert.DoesNotContain("POST /sindri/board-cards", rig.Sindri.Calls, StringComparer.Ordinal);

        rig.Sindri.On("GET /sindri/boards/brd_auto/bindings", """{"board":"brd_auto","autoMove":true,"bindings":[{"id":"bnd_2","board":"brd_auto","column":"Build","event":"card_entered","actionName":null,"filter":null,"workflow":"ship-v1","workflowRevision":1,"specHash":null,"repo":null,"inputMap":null,"outcomeDestination":null,"paused":false,"disabled":false,"revision":1,"updatedAt":"2026-01-01T00:00:00Z"}]}""");
        rig.Sindri.On("POST /sindri/board-cards", """{"card":{"id":"crd_9","column":"Backlog","title":"Draft task","handsOff":false,"version":1},"changed":true}""");
        rig.Sindri.On("POST /sindri/board-cards/hands-off", """{"card":{"id":"crd_9","column":"Backlog","title":"Draft task","handsOff":true,"version":2},"changed":true}""");
        var handsOffAdd = await dispatcher.DispatchAsync(new IntentRequest("AddBoardCard") { Board = "Ship", Title = "Draft task" }, ct);
        Assert.True(handsOffAdd.Ok && !handsOffAdd.RequiresForeground);
        Assert.Contains("with hands-off on", handsOffAdd.Spoken, StringComparison.Ordinal);
        Assert.Contains("POST /sindri/board-cards", rig.Sindri.Calls, StringComparer.Ordinal);
        Assert.Contains("POST /sindri/board-cards/hands-off", rig.Sindri.Calls, StringComparer.Ordinal);

        var boardsBefore = rig.Sindri.Calls.Count(static c => c == "GET /sindri/boards");
        rig.Sindri.On("GET /sindri/boards/brd_auto", """{"boards":[],"board":{"board":{"id":"brd_auto","name":"Ship","columns":["Backlog","Build"],"autoMove":true},"cards":[{"card":{"id":"crd_9","column":"Backlog","title":"Draft task","handsOff":true,"version":2}}],"prOnly":[],"leftBehind":0}}""");
        var boardStatus = await dispatcher.DispatchAsync(new IntentRequest("CheckBoardStatus") { Board = "ship" }, ct);
        Assert.True(boardStatus.Ok);
        Assert.Contains("Draft task", boardStatus.Spoken, StringComparison.Ordinal);
        Assert.Contains("on studio-mac", boardStatus.Spoken, StringComparison.Ordinal);
        Assert.Equal(boardsBefore, rig.Sindri.Calls.Count(static c => c == "GET /sindri/boards"));
    }

    private static async Task AssertReviewsAndUtf8DispatchAsync(PhoneRig rig, PhoneIntentDispatcher dispatcher, CancellationToken ct)
    {
        rig.Sindri.On("GET /sindri/reviews", """{"login":"joi","loginPrompt":null,"notice":null,"freshness":[],"stale":null,"library":{"state":"empty","docs":0,"withErrors":0,"unreadableRoots":0,"text":"Library: 0 docs"},"waitingCount":0,"groups":[],"empty":null,"connect":null}""");
        var zeroReviews = await dispatcher.DispatchAsync(new IntentRequest("CheckReviews"), ct);
        Assert.True(zeroReviews.Ok);
        Assert.Equal("No PRs waiting for review on studio-mac.", zeroReviews.Spoken);

        var raw = Encoding.UTF8.GetBytes("""{"intent":"CheckNeedsYou"}""");
        var replyBytes = await dispatcher.DispatchUtf8Async(raw, ct);
        var reply = IntentBridgeMarshaling.DecodeResponse(replyBytes);
        Assert.True(reply.IsSuccess && reply.Value.Ok);
        Assert.Contains("Title of DEC-3", reply.Value.Spoken, StringComparison.Ordinal);
    }
}
