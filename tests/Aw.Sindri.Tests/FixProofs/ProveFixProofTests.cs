using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Boards;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>A card's repair is proved by its frozen check on two commits, and the proof belongs to that check and that commit (issue 7049).</summary>
[Lane(TestLane.Unit)]
public sealed partial class ProveFixProofTests
{
    private const string Checkout = "/repos/api";
    private const string Folder = "/repos/.aw/sindri-open-LCH-00000000000000000000000000000007";
    private const string Script = """{"route":"/","role":"visitor","viewports":["desktop"],"steps":[{"action":"goto"},{"action":"click"}]}""";

    private static readonly LaunchId _launch = LaunchId.From("LCH-00000000000000000000000000000007");
    private static readonly string _old = new('a', 40);
    private static readonly string _new = new('b', 40);
    private static readonly string _next = new('c', 40);
    private static readonly string _base = new('e', 40);
    private static readonly PullRepo _repo = new("github.com", "acme", "api");
    private static readonly byte[] _png = [1, 2, 3];

    private readonly FakeProofApps _apps = new FakeProofApps().At(_old, new Uri("http://127.0.0.1:1001")).At(_new, new Uri("http://127.0.0.1:1002"));
    private readonly Checks _checks = new();
    private readonly Commits _commits = new();
    private readonly Store _store = new();
    private readonly Launches _launches = new();
    private readonly FakePullRequests _pulls = new(["github.com"]) { BranchChecks = { ["main"] = [new BranchCommitChecks(_base, [])] } };
    private readonly FakeReviewFacts _facts = new();
    private readonly FakeOpenPrIndex _closed = new();
    private CardGateRig _rig = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_retry_publishes_one_proof_and_one_board_event()
    {
        var card = await Card();
        var hash = (await Freeze(card, Script)).Value.Hash;
        _ = (await Prove(card)).Value;
        _ = (await Prove(card)).Value;
        var slice = _rig.H.Boards.Slice;
        var entry = Assert.Single(slice.Store.Events, static e => e.Envelope.Type == EventTypes.BoardCardProofRecorded);
        Assert.Equal($"board.card.proof.recorded:{card.Value}:{_new}:{hash}", entry.IdempotencyKey);
        var payload = slice.Events.Payload<BoardCardProofRecorded>(entry).Value;
        Assert.Equal("sindri:fix-check", payload.Provenance);
        Assert.Equal("3/3 pass", payload.PrimaryOutcome?.After);
        _ = Assert.Single((await _store.History(card, Token)).Value.Proofs);
        Assert.Equal(new ProofTally(2, 0, 0, 0), (await Read(card)).Value.Tally);
        await _rig.H.Rebuild();
        var detail = await _rig.H.Detail(card);
        Assert.Equal(1, detail.Card.ProofSummary?.ObjectiveCount);
        Assert.Equal(BoardCardChange.ProofRecorded, detail.History[^1].Change);
    }

    [Fact]
    public async Task A_refused_ledger_write_leaves_no_proof()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _rig.H.Boards.Slice.Store.FailAppend = static e => e.Envelope.Type == EventTypes.BoardCardProofRecorded ? SindriErrors.EngineUnavailable.With("failed") : null;
        Assert.True((await Prove(card)).IsError);
        Assert.Empty((await _store.History(card, Token)).Value.Proofs);
    }

    [Fact]
    public async Task A_repair_that_works_is_fixed_and_the_proof_names_its_check_and_commit()
    {
        var card = await Card();
        var hash = (await Freeze(card, Script)).Value.Hash;

        var proof = (await Prove(card)).Value.Proof;

        Assert.Equal((ProofVerdict.Fixed, hash, _old, _new), (proof.Verdict, proof.CheckHash, proof.OldCommit, proof.NewCommit));
        Assert.Equal(ProofStatus.Proven, (await Read(card)).Value.Status);
        Assert.Equal(6, proof.Runs.Count);
        Assert.Equal([ProofSide.Old, ProofSide.New], proof.Pictures);
        Assert.Equal(["start a", "stop a", "start b", "stop b"], _apps.Calls, StringComparer.Ordinal);
        Assert.Equal(ProofAge.Current, (await Read(card)).Value.Age);
        Assert.Equal(Convert.ToBase64String(_png), (await Picture(card, "new")).Value.Png);
    }

    [Fact]
    public async Task A_repair_that_does_nothing_and_a_check_that_is_always_green_are_not_fixed()
    {
        var card = await Card();
        _ = await Freeze(card, Script);

        _checks.On(1002, ProofAnswer.Failed);
        Assert.Equal(ProofVerdict.StillThere, (await Prove(card)).Value.Proof.Verdict);
        _checks.On(1001, ProofAnswer.Passed);
        _checks.On(1002, ProofAnswer.Passed);
        Assert.Equal(ProofVerdict.NeverFailed, (await Prove(card)).Value.Proof.Verdict);
    }

    [Fact]
    public async Task Two_of_three_comes_and_goes()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _checks.On(1002, ProofAnswer.Passed, ProofAnswer.Failed, ProofAnswer.Passed);

        Assert.Equal(ProofVerdict.ComesAndGoes, (await Prove(card)).Value.Proof.Verdict);
        Assert.Equal(ProofStatus.Inconclusive, (await Read(card)).Value.Status);
    }

    [Fact]
    public async Task An_app_that_does_not_start_is_cant_tell_with_its_reason()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _ = _apps.Fails(_new, SindriErrors.ProofAppFailed, "The app ended with 1");

        var proof = (await Prove(card)).Value.Proof;

        Assert.Equal(ProofVerdict.CantTell, proof.Verdict);
        Assert.Contains("The app ended with 1", proof.Reason, StringComparison.Ordinal);
        Assert.Equal([ProofSide.Old], proof.Pictures);
    }

    [Fact]
    public async Task A_run_that_says_nothing_ends_the_runs()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _checks.On(1001, ProofAnswer.Failed, ProofAnswer.Unknown);

        var proof = (await Prove(card)).Value.Proof;

        Assert.Equal((ProofVerdict.CantTell, 2), (proof.Verdict, proof.Runs.Count));
        Assert.Equal(["start a", "stop a"], _apps.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_app_that_may_not_be_started_writes_no_proof()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _ = _apps.Fails(_old, SindriErrors.ProofAppsMissing, "not yet");

        Assert.Equal("SND-PROOF-003", (await Prove(card)).Error.Code);

        Assert.Null((await Read(card)).Value.Proof);
    }

    [Fact]
    public async Task The_next_commit_and_another_check_make_the_proof_out_of_date()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _ = (await Prove(card)).Value;

        _commits.Head = _next;
        Assert.Equal(ProofAge.CommitChanged, (await Read(card)).Value.Age);
        Assert.Equal(ProofStatus.Stale, (await Read(card)).Value.Status);
        _commits.Head = null;
        Assert.Equal(ProofAge.CommitUnknown, (await Read(card)).Value.Age);
        _commits.Head = _new;
        Assert.False((await Freeze(card, Script)).Value.Changed);
        Assert.Equal(ProofAge.Current, (await Read(card)).Value.Age);
        Assert.True((await Freeze(card, Script + " ")).Value.Changed);
        Assert.Equal(ProofAge.CheckChanged, (await Read(card)).Value.Age);
    }

    [Fact]
    public async Task A_check_changed_between_runs_stops_the_job_without_a_verdict()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _checks.Before = () => _store.Held = FrozenProofCheck.Of(card, Script + " ", KnownInstants.Epoch, "agent");

        var result = await Prove(card);

        Assert.True(result.IsError);
        Assert.Equal("SND-PROOF-001", result.Error.Code);
        Assert.Equal(Script, Assert.Single(_checks.Scripts));
        Assert.Null((await Read(card)).Value.Proof);
        Assert.Equal(["start a", "stop a"], _apps.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_card_with_a_pull_request_uses_its_head()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        await Pull(card, _new);
        _commits.Head = _next;

        var proof = (await Prove(card)).Value.Proof;

        Assert.Equal((_old, _new), (proof.OldCommit, proof.NewCommit));
        Assert.Equal(ProofAge.CommitUnknown, (await Read(card)).Value.Age);
        Stored(_next, proof.At.AddMinutes(-1));
        Assert.Equal(ProofStatus.Stale, (await Read(card)).Value.Status);
        Stored(_next, proof.At.AddMinutes(1));
        Assert.Equal(ProofAge.CommitChanged, (await Read(card)).Value.Age);
        Assert.Equal(ProofStatus.Stale, (await Read(card)).Value.Status);
        _ = _facts.With(Snapshot([]));
        _ = _closed.AnswerPulls(("acme/api#7", new ClosedPull(Merged: true, _new)));
        Assert.Equal(ProofAge.Current, (await Read(card)).Value.Age);
    }

    [Fact]
    public async Task The_answer_says_what_was_checked_and_how_often()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        Assert.Null((await Read(card)).Value.Tally);
        _checks.On(1002, ProofAnswer.Passed, ProofAnswer.Failed, ProofAnswer.Passed);
        Assert.Null((await Prove(card)).Value.Proof.OldNamedBy);
        _checks.On(1002, ProofAnswer.Passed);

        using (_rig.H.Boards.Session())
        {
            _ = (await Prove(card, _old)).Value;
        }

        var read = (await Read(card)).Value;
        Assert.StartsWith("session:", read.Proof!.OldNamedBy, StringComparison.Ordinal);
        Assert.Equal(ProofWords.Of(Script), read.Proof.Steps, StringComparer.Ordinal);
        Assert.Equal(read.Check, read.Proof.Steps, StringComparer.Ordinal);
        Assert.Equal(new ProofTally(Times: 2, Others: 1, OthersHere: 1, WithoutVerdict: 0), read.Tally);
    }

    [Fact]
    public async Task A_push_while_the_check_runs_makes_the_proof_out_of_date()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        await Pull(card, _new);
        var asked = _rig.H.Boards.Slice.Clock.GetUtcNow();
        _checks.Before = () => _rig.H.Boards.Slice.Clock.Advance(TimeSpan.FromMinutes(1));

        _ = (await Prove(card)).Value;
        Stored(_next, asked.AddSeconds(30));

        Assert.Equal(ProofAge.CommitChanged, (await Read(card)).Value.Age);
        Assert.Equal(ProofStatus.Stale, (await Read(card)).Value.Status);
    }

    [Fact]
    public async Task Every_start_is_counted()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _checks.Before = static () => throw new OperationCanceledException();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await Prove(card));

        Assert.Equal(new ProofTally(Times: 1, Others: 0, OthersHere: 0, WithoutVerdict: 1), (await Read(card)).Value.Tally);
    }

    [Fact]
    public async Task Without_a_check_or_two_commits_nothing_starts()
    {
        var card = await Card();
        Assert.Equal("SND-PROOF-006", (await Prove(card)).Error.Code);
        Assert.Equal("SND-PROOF-001", (await Freeze(card, "{}")).Error.Code);
        _ = await Freeze(card, Script);

        _commits.Head = _old;
        Assert.Equal("SND-PROOF-002", (await Prove(card)).Error.Code);
        _commits.Head = _new;
        Assert.Equal("SND-PROOF-002", (await Prove(card, old: _next)).Error.Code);

        Assert.Empty(_apps.Calls);
    }

    [Fact]
    public async Task Losing_the_app_during_an_assertion_is_not_a_reproduction()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _checks.Before = () => _apps.Ready = false;

        var proof = (await Prove(card)).Value.Proof;

        Assert.Equal(ProofAnswer.Unknown, Assert.Single(proof.Runs).Answer);
        Assert.Equal(ProofStatus.Inconclusive, (await Read(card)).Value.Status);
    }
}
