using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Boards;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>The board's own command proves a card on the live head, for the owner and for a workflow; a pack from elsewhere counts on the owner's word only. The store and its signatures are real.</summary>
[Lane(TestLane.Integration)]
public sealed partial class DeterministicProofRunnerTests : IDisposable
{
    private const string Checkout = "/repos/api";
    private const string Printed = """SINDRI_PROOF_OUTCOME_JSON:{"headline":"Size","metric":"KB","before":"65.8","after":"9.4","delta":"-86%","evidenceRef":"stdout","kind":"objective","shape":"metricDelta","improved":true}""";

    private static readonly BoardId _board = BoardId.From("brd-proof");
    private static readonly string _head = new('b', 40);
    private static readonly string _pushed = new('c', 40);
    private static readonly PullRepo _repo = new("github.com", "acme", "api");

    private readonly TempHome _home = new();
    private readonly ProofAttestationKey _key = new();
    private readonly FakePullRequests _pulls = new(["github.com"]);
    private readonly Commands _commands = new();
    private FileProofStore? _store;
    private CardGateRig _rig = null!;
    private FakePull _pull = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FileProofStore Store => _store ??= new FileProofStore(new FakeSindriHome(_home.Path), ledger: null, _key);

    public void Dispose()
    {
        _store?.Dispose();
        _home.Dispose();
    }

    [Theory]
    [InlineData("human:cli")]
    [InlineData("service:workflow")]
    public async Task The_boards_command_proves_the_live_head_and_the_card_shows_before_and_after(string by)
    {
        var card = await Card();

        var proof = (await Prove(card, by: by)).Value.Proof;

        Assert.Equal((Checkout, 7, _head), (_commands.Asked!.RepoPath, _commands.Asked.Pull, _commands.Asked.Head));
        Assert.Equal((ProofKind.VerificationPack, ProofVerdict.Fixed, _head), (proof.Kind, proof.Verdict, proof.NewCommit));
        Assert.True(ProofSources.IsBoardRun(proof.Provenance), proof.Provenance);
        Assert.Equal(proof.PackDigest, (await Store.History(card, Token)).Value.Newest!.PackDigest);
        await _rig.H.Boards.CatchUp();
        var summary = (await _rig.Row(card)).ProofSummary!;
        Assert.Equal(("65.8", "9.4"), (summary.PrimaryOutcome!.Before, summary.PrimaryOutcome.After));
        Assert.Null(BoardCardProofSummary.MergeProblem(summary, _head, automatic: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_agent_may_neither_run_the_command_nor_hand_in_a_pack(bool mate)
    {
        var card = await Card();
        var caller = mate ? A.Caller().Mate() : A.Caller().Session();

        Assert.Equal("SND-AUTH-002", (await Prove(card, caller: caller)).Error.Code);
        Assert.Equal("SND-AUTH-002", (await Ingest(card, Pack(card), attest: true, caller)).Error.Code);
        Assert.Null(_commands.Asked);
        await Unproven(card);
    }

    [Fact]
    public async Task Another_commit_than_the_live_head_starts_no_command()
    {
        var card = await Card();

        Assert.Equal("SND-PROOF-007", (await Prove(card, _pushed)).Error.Code);
        Assert.Null(_commands.Asked);
    }

    [Fact]
    public async Task A_push_while_the_command_runs_proves_nothing()
    {
        var card = await Card();
        _commands.During = () => _pull.HeadSha = _pushed;

        Assert.Equal("SND-PROOF-007", (await Prove(card)).Error.Code);
        await Unproven(card);
    }

    [Fact]
    public async Task A_board_without_a_command_is_refused_even_when_an_agent_froze_a_check()
    {
        var card = await Card(command: false);
        Assert.True((await Store.Freeze(FrozenProofCheck.Of(card, """{"steps":[]}""", KnownInstants.Epoch, "session:mcp"), Token)).IsSuccess);

        Assert.Equal("SND-PROOF-010", (await Prove(card)).Error.Code);
        Assert.Null(_commands.Asked);
    }

    [Fact]
    public async Task A_proven_head_needs_a_look_again_once_the_board_asks_for_one()
    {
        var card = await Card();
        _ = (await Prove(card)).Value;
        await _rig.H.Boards.CatchUp();
        await Runner(needsLook: true);

        _ = (await Prove(card)).Value;

        await _rig.H.Boards.CatchUp();
        Assert.NotNull(BoardCardProofSummary.MergeProblem((await _rig.Row(card)).ProofSummary, _head, automatic: true));
    }

    [Theory]
    [InlineData(2, Printed, "SND-PROOF-009")]
    [InlineData(1, Printed, "SND-PROOF-011")]
    [InlineData(0, "all good", "SND-PROOF-011")]
    public async Task A_command_that_fails_or_shows_no_outcome_proves_nothing(int exit, string printed, string code)
    {
        var card = await Card();
        _commands.Answer = new ProofCommandRun(exit, printed, "line one\nline two", Pack: null, _commands.Answer.Pictures);

        var refused = (await Prove(card)).Error;

        Assert.Equal(code, refused.Code);
        Assert.DoesNotContain('\n', refused.Message);
        await Unproven(card);
    }

    [Theory]
    [InlineData(2, ProofFailureKind.AssertionFailed)]
    [InlineData(1, ProofFailureKind.ToolError)]
    [InlineData(0, ProofFailureKind.None)]
    public async Task The_gate_says_whether_the_change_or_the_command_failed(int exit, ProofFailureKind kind)
    {
        var card = await Card();
        var complaint = exit == 0 ? string.Empty : "no database";
        _commands.Answer = _commands.Answer with { ExitCode = exit, Stderr = complaint };

        var read = (await Gate().Evaluate(card, _head, run: true, Token)).Value;

        Assert.Equal((kind, exit, exit == 0, complaint), (read.FailureKind, read.ExitCode, read.Proven, read.StderrTail));
    }

    [Fact]
    public async Task The_gate_blames_nobody_for_a_commit_that_was_replaced()
    {
        var card = await Card();

        var read = (await Gate().Evaluate(card, _pushed, run: true, Token)).Value;

        Assert.Equal((ProofFailureKind.MissingProof, -1), (read.FailureKind, read.ExitCode));
    }

    [Fact]
    public async Task A_proof_the_ledger_refused_is_proven_by_the_next_run()
    {
        var card = await Card();
        _rig.H.Boards.Slice.Store.FailAppend = static e => e.Envelope.Type == EventTypes.BoardCardProofRecorded ? SindriErrors.EngineUnavailable.With("failed") : null;
        Assert.True((await Prove(card)).IsError);
        await Unproven(card);
        _rig.H.Boards.Slice.Store.FailAppend = null;

        Assert.True((await Prove(card)).IsSuccess);
        _ = Assert.Single((await Store.History(card, Token)).Value.Proofs);
    }

    [Fact]
    public async Task A_pack_from_elsewhere_needs_the_owners_word_and_never_allows_an_automatic_merge()
    {
        var card = await Card();

        Assert.Equal("SND-PROOF-007", (await Ingest(card, Pack(card), attest: false)).Error.Code);
        Assert.Equal("SND-PROOF-007", (await Ingest(card, Pack(card).Replace(_head, _pushed, StringComparison.Ordinal), attest: true)).Error.Code);
        await Unproven(card);
        var proof = (await Ingest(card, Pack(card), attest: true)).Value.Proof;

        Assert.False(ProofSources.IsBoardRun(proof.Provenance), proof.Provenance);
        await _rig.H.Boards.CatchUp();
        var summary = (await _rig.Row(card)).ProofSummary;
        Assert.NotNull(BoardCardProofSummary.MergeProblem(summary, _head, automatic: true));
        Assert.Null(BoardCardProofSummary.MergeProblem(summary, _head, automatic: false));
    }

    private static string Pack(BoardCardId card) =>
        $$"""{"schema":"evidence-pack/v1","card_id":"{{card.Value}}","head":"{{_head}}","verdict":"PASS","outcomes":[{{Printed[(Printed.IndexOf(':', StringComparison.Ordinal) + 1)..]}}]}""";

    private async Task Unproven(BoardCardId card)
    {
        Assert.Empty((await Store.History(card, Token)).Value.Proofs);
        Assert.DoesNotContain(_rig.H.Boards.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.BoardCardProofRecorded);
    }

    private async Task<BoardCardId> Card(bool command = true)
    {
        _rig = await CardGateRig.Start();
        _rig.H.Boards.Profile(new RepoEntry("api", Checkout));
        _ = _rig.H.Boards.Tree.Checkout(Checkout, "git@github.com:acme/api.git");
        await _rig.H.Record(EventTypes.BoardCreated, new BoardCreated(_board, "Proof", ["To Do", "Done"], "acme/api"), "test.board");
        if (command)
        {
            await Runner(needsLook: false);
        }

        await _rig.H.Boards.CatchUp();
        var card = (await _rig.H.Cards().Upsert(new BoardCardUpsert(_board, BoardCardIds.Local("a"), "Card a"), Token)).Value.Card.Id;
        _pull = _pulls.Add(_repo, 7, "repair", _head);
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, "acme/api#7") { Primary = true }, Token)).Value;
        await _rig.H.Boards.CatchUp();
        return card;
    }

    private async Task Runner(bool needsLook)
    {
        await _rig.H.Record(EventTypes.BoardSettingsUpdated, new BoardSettingsUpdated(_board, ProofRunner: new ProofRunnerConfig(["bash", "prove.sh"], ProofRunnerMode.CliStdout, NeedsSubjective: needsLook)), "test.runner:" + needsLook);
        await _rig.H.Boards.CatchUp();
    }

    private async Task<Result<ProveFixResult>> Prove(BoardCardId card, string? head = null, string by = "human:cli", CallerContextBuilder? caller = null)
    {
        var slice = _rig.H.Boards.Slice;
        using var entered = slice.Callers.Enter(by == "service:workflow" ? CallerContext.Service("workflow", slice.Ids) : (caller ?? A.Caller().Human()).Build());
        return await ProofRunner().Handle(new RunBoardProofRequest(card.Value, head ?? _head), Token);
    }

    private async Task<Result<ProveFixResult>> Ingest(BoardCardId card, string pack, bool attest, CallerContextBuilder? caller = null)
    {
        var slice = _rig.H.Boards.Slice;
        using var entered = slice.Callers.Enter((caller ?? A.Caller().Human()).Build());
        return await new IngestProofPackService(slice.Callers, Targets(), Recorder(), slice.Ids).Handle(new IngestProofPackRequest(card.Value, pack, attest), Token);
    }

    private DeterministicProofRunner ProofRunner()
    {
        var slice = _rig.H.Boards.Slice;
        var repos = new BoardRepos(slice.Profiles, _rig.H.Boards.Tree, slice.Clock, _rig.H.Boards.Seen);
        return new(slice.Callers, Targets(), repos, _commands, Recorder(), slice.Ids);
    }

    private CardProofGate Gate() =>
        new(ProofRunner(), Targets(), _rig.H.Boards.Slice.Callers, _rig.H.Boards.Views.Views, _rig.H.Boards.Slice.Store, _rig.H.Progress());

    private ProofTargets Targets() => new(_rig.H.Cards(), _rig.H.Boards.Views.Views, _pulls);

    private ProofPackRecorder Recorder()
    {
        var slice = _rig.H.Boards.Slice;
        return new(new FileProofPacks(new FakeSindriHome(_home.Path), _key), new ProofRecorder(Store, slice.Callers, _rig.Gate, slice.Store, slice.Held, slice.Events, NullLogger<ProofRecorder>.Instance), slice.Clock);
    }

    private sealed class Commands : IProofCommands
    {
        internal ProofCommandAsk? Asked { get; private set; }

        internal Action? During { get; set; }

        internal ProofCommandRun Answer { get; set; } = new(0, Printed, string.Empty, Pack: null, new Dictionary<ProofSide, ReadOnlyMemory<byte>>());

        public ValueTask<Result<ProofCommandRun>> Run(ProofCommandAsk ask, CancellationToken cancellationToken)
        {
            Asked = ask;
            During?.Invoke();
            return ValueTask.FromResult<Result<ProofCommandRun>>(Answer);
        }
    }
}
