using Aw.Sindri.Core.Linear;
using Xunit;

namespace Aw.Sindri.Testing;

/// <summary>Contract suite every <see cref="ILinearTriageStore"/> honours, run against both <see cref="FakeLinearTriageStore"/> and the file adapter.</summary>
public abstract class LinearTriageStoreContractTests
{
    private static readonly DateTimeOffset _at = new(2026, 12, 18, 2, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Creates a fresh, empty store under test.</summary>
    /// <returns>The store.</returns>
    protected abstract ILinearTriageStore Create();

    [Fact]
    public async Task Read_before_any_write_is_empty()
    {
        var read = await Create().Read(Token);

        Expect.True(read.IsSuccess);
        Expect.True(read.Value.OnCallBaselineAt is null);
        Expect.Equal(0, read.Value.Decisions.Count);
        Expect.Equal(0, read.Value.Receipts.Count);
        Expect.Equal(0, read.Value.SeenDeliveries.Count);
    }

    [Fact]
    public async Task Record_action_persists_decision_and_receipt_and_overwrites_by_case_insensitive_issue_key()
    {
        var store = Create();
        var firstRecord = new LinearTriageRecord("ENG-42", LinearTriageActionKind.Snooze, _at, _at.AddHours(4), DuplicateOf: null, RunRef: null, SyncedToLinear: false, "Snoozed ENG-42 for 4h");
        var firstReceipt = new LinearTriageReceipt("11111111-2222-4333-8444-555555555555", "ENG-42", LinearTriageActionKind.Snooze, SyncedToLinear: false, RunRef: null, WorkflowStatus: null, "Snoozed ENG-42 for 4h", _at);
        Expect.True((await store.RecordAction(firstRecord, firstReceipt, Token)).IsSuccess);

        var later = _at.AddHours(5);
        var secondRecord = new LinearTriageRecord("eng-42", LinearTriageActionKind.AcceptAndStart, later, SnoozeUntil: null, DuplicateOf: null, RunRef: "bug-to-pr@1:1", SyncedToLinear: true, "Accepted ENG-42 · started bug-to-pr (bug-to-pr@1:1)");
        var secondReceipt = new LinearTriageReceipt("22222222-3333-4444-8555-666666666666", "eng-42", LinearTriageActionKind.AcceptAndStart, SyncedToLinear: true, RunRef: "bug-to-pr@1:1", WorkflowStatus: "started", "Accepted ENG-42 · started bug-to-pr (bug-to-pr@1:1)", later);
        Expect.True((await store.RecordAction(secondRecord, secondReceipt, Token)).IsSuccess);

        var snapshot = (await store.Read(Token)).Value;
        Expect.Equal(1, snapshot.Decisions.Count);
        Expect.Equal(secondRecord, snapshot.Decisions["ENG-42"]);
        Expect.Equal(2, snapshot.Receipts.Count);
        Expect.Equal(firstReceipt, snapshot.Receipts[firstReceipt.ClientKey]);
        Expect.Equal(secondReceipt, snapshot.Receipts[secondReceipt.ClientKey]);
    }

    [Fact]
    public async Task Record_action_updates_existing_receipt_for_same_client_key()
    {
        var store = Create();
        const string client = "33333333-4444-4555-8666-777777777777";
        var pendingRecord = new LinearTriageRecord("ENG-55", LinearTriageActionKind.AcceptAndStart, _at, SnoozeUntil: null, DuplicateOf: null, RunRef: null, SyncedToLinear: false, "Accepted ENG-55 · starting bug-to-pr");
        var pendingReceipt = new LinearTriageReceipt(client, "ENG-55", LinearTriageActionKind.AcceptAndStart, SyncedToLinear: false, RunRef: null, WorkflowStatus: "pending", "Accepted ENG-55 · starting bug-to-pr", _at);
        Expect.True((await store.RecordAction(pendingRecord, pendingReceipt, Token)).IsSuccess);

        var startedRecord = pendingRecord with { RunRef = "bug-to-pr@1:2", Message = "Accepted ENG-55 · started bug-to-pr (bug-to-pr@1:2)" };
        var startedReceipt = pendingReceipt with { RunRef = "bug-to-pr@1:2", WorkflowStatus = "started", Message = "Accepted ENG-55 · started bug-to-pr (bug-to-pr@1:2)" };
        Expect.True((await store.RecordAction(startedRecord, startedReceipt, Token)).IsSuccess);

        var snapshot = (await store.Read(Token)).Value;
        Expect.Equal(1, snapshot.Receipts.Count);
        Expect.Equal(startedReceipt, snapshot.Receipts[client]);
        Expect.Equal(startedRecord, snapshot.Decisions["ENG-55"]);
    }

    [Fact]
    public async Task Mark_on_call_baseline_records_first_timestamp_and_never_overwrites_it()
    {
        var store = Create();
        Expect.True((await store.MarkOnCallBaseline(_at, Token)).IsSuccess);
        Expect.True((await store.MarkOnCallBaseline(_at.AddHours(3), Token)).IsSuccess);

        var snapshot = (await store.Read(Token)).Value;
        Expect.Equal<DateTimeOffset?>(_at, snapshot.OnCallBaselineAt);
    }

    [Fact]
    public async Task Record_on_call_delivery_deduplicates_keys_and_preserves_other_state()
    {
        var store = Create();
        Expect.True((await store.MarkOnCallBaseline(_at, Token)).IsSuccess);
        Expect.True((await store.RecordOnCallDelivery("del-1", Token)).IsSuccess);
        Expect.True((await store.RecordOnCallDelivery("del-2", Token)).IsSuccess);
        Expect.True((await store.RecordOnCallDelivery("del-1", Token)).IsSuccess);

        var snapshot = (await store.Read(Token)).Value;
        Expect.Equal<DateTimeOffset?>(_at, snapshot.OnCallBaselineAt);
        Expect.Equal(2, snapshot.SeenDeliveries.Count);
        Expect.True(snapshot.SeenDeliveries.Contains("del-1"));
        Expect.True(snapshot.SeenDeliveries.Contains("del-2"));
    }
}
