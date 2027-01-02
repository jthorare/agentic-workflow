using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Boards;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.FixProofs;

public sealed partial class ProveFixProofTests
{
    private async Task<BoardCardId> Card()
    {
        _rig = await CardGateRig.Start();
        _rig.H.Boards.Profile(new RepoEntry("api", Checkout));
        _ = _rig.H.Boards.Tree.Checkout(Checkout, "git@github.com:acme/api.git");
        var card = await _rig.Card("a");
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(_launch)), Token)).Value;
        await _rig.H.Boards.CatchUp();
        return card;
    }

    private async Task<Result<FreezeProofCheckResponse>> Freeze(BoardCardId card, string script)
    {
        using var caller = _rig.H.Boards.Session();
        return await new FreezeProofCheckService(_rig.H.Boards.Slice.Callers, _rig.H.Cards(), _store, _rig.H.Boards.Slice.Clock).Handle(new FreezeProofCheckRequest(card.Value, script), Token);
    }

    private async Task Pull(BoardCardId card, string head)
    {
        var pull = _pulls.Add(_repo, 7, "repair", head);
        pull.BaseSha = _base;
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, "acme/api#7") { Primary = true }, Token)).Value;
        await _rig.H.Boards.CatchUp();
    }

    private void Stored(string head, DateTimeOffset at) => _facts.With(Snapshot([new ReviewPull("acme/api", 7, "t", "a", Draft: true, at, at, head, [], [], ReviewersRead: true, [])]));

    private static ReviewFactsSnapshot Snapshot(IReadOnlyList<ReviewPull> pulls) => new(pulls, Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: []));

    private ProofPulls Pulls() => new(new FakeForgeRepos().Put(Checkout, _repo), _pulls, _facts, _closed);

    private ValueTask<Result<ProveFixResult>> Prove(BoardCardId card, string? old = null) =>
        new ProveFixService(_rig.H.Cards(), Places(), new ProofCommitPairs(_commits, Pulls()), new ProofRunner(_apps, _checks, _store, new FakeJobContextAccessor()), _rig.H.Boards.Slice.Callers, _rig.H.Boards.Slice.Clock,
            new ProofRecorder(_store, _rig.H.Boards.Slice.Callers, _rig.Gate, _rig.H.Boards.Slice.Store, _rig.H.Boards.Slice.Held, _rig.H.Boards.Slice.Events, NullLogger<ProofRecorder>.Instance)).Handle(new ProveFixRequest(card.Value, old), Token);

    private ValueTask<Result<GetFixProofResponse>> Read(BoardCardId card) => new GetFixProofService(_rig.H.Cards(), _store, Places(), _commits, Pulls()).Handle(new GetFixProofRequest(card.Value), Token);

    private ValueTask<Result<GetProofPictureResponse>> Picture(BoardCardId card, string side) => new GetProofPictureService(_store).Handle(new GetProofPictureRequest(card.Value, side), Token);

    private CardWorkplaces Places() => new(_rig.H.Boards.Views.Views, _launches, new BoardRepos(_rig.H.Boards.Slice.Profiles, _rig.H.Boards.Tree, _rig.H.Boards.Slice.Clock, _rig.H.Boards.Seen));

    // answers by port, in turn; the last answer repeats
    private sealed class Checks : IProofChecks
    {
        private readonly Dictionary<int, Queue<ProofAnswer>> _answers = new() { [1001] = new([ProofAnswer.Failed]), [1002] = new([ProofAnswer.Passed]) };

        public Action? Before { get; set; }

        public List<string> Scripts { get; } = [];

        public void On(int port, params ProofAnswer[] answers) => _answers[port] = new(answers);

        public ValueTask<ProofCheckRun> Run(string script, Uri address, string commit, CancellationToken cancellationToken)
        {
            Before?.Invoke();
            Scripts.Add(script);
            var left = _answers[address.Port];
            var answer = left.Count > 1 ? left.Dequeue() : left.Peek();
            return ValueTask.FromResult(new ProofCheckRun(answer, answer == ProofAnswer.Passed ? null : "why", _png));
        }
    }

    private sealed class Commits : IProofCommits
    {
        public string? Head { get; set; } = _new;

        public ValueTask<string?> Find(string checkout, string commit, CancellationToken cancellationToken) =>
            ValueTask.FromResult(!string.Equals(checkout, Folder, StringComparison.Ordinal) ? null : string.Equals(commit, "HEAD", StringComparison.Ordinal) ? Head : commit);

        public ValueTask<string?> Start(string checkout, string commit, string other, CancellationToken cancellationToken) => ValueTask.FromResult(string.Equals(other, _base, StringComparison.Ordinal) ? _old : null);

        public ValueTask<bool> Follows(string checkout, string newer, string older, CancellationToken cancellationToken) => ValueTask.FromResult(string.CompareOrdinal(older, newer) < 0);
    }

    private sealed class Store : IProofStore
    {
        public IReadOnlyList<ProofEvidence> Evidence(FixProof proof) => [];

        private readonly List<FixProof> _proofs = [];
        private int _starts;
        private int _reused;

        public void RestoreFirst() => _proofs.RemoveRange(1, _proofs.Count - 1);
        private readonly Dictionary<ProofSide, ReadOnlyMemory<byte>> _pictures = [];

        public FrozenProofCheck? Held { get; set; }

        public ValueTask<Result<FrozenProofCheck?>> Check(BoardCardId card, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Held));

        public ValueTask<Result<Unit>> Freeze(FrozenProofCheck check, CancellationToken cancellationToken)
        {
            Held = check;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        public ValueTask<Result<Unit>> Begin(BoardCardId card, DateTimeOffset at, CancellationToken cancellationToken)
        {
            _starts++;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        public ValueTask<Result<ProofHistory>> History(BoardCardId card, CancellationToken cancellationToken) => ValueTask.FromResult<Result<ProofHistory>>(new ProofHistory([.. _proofs], _starts) { Reused = _reused });

        public async ValueTask<Result<Unit>> Add(FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures, ProofCommit commit, CancellationToken cancellationToken)
        {
            if (!string.Equals(Held?.Hash, proof.CheckHash, StringComparison.Ordinal) || ProofRules.Decide(proof.Runs).Verdict != proof.Verdict)
            {
                return Core.SindriErrors.ProofCheckInvalid.With("The check changed");
            }

            if (commit.Reuse)
            {
                _reused++;
                return Unit.Value;
            }

            var result = await commit.Append(proof, cancellationToken);
            return result.IsError ? result.Error : await Add(proof, pictures, cancellationToken);
        }

        public ValueTask<Result<Unit>> Add(FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures, CancellationToken cancellationToken)
        {
            _proofs.Add(proof);
            foreach (var (side, png) in pictures)
            {
                _pictures[side] = png;
            }

            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        public ValueTask<Result<ReadOnlyMemory<byte>?>> Picture(BoardCardId card, ProofSide side, string key, CancellationToken cancellationToken) =>
            Picture(card, side, cancellationToken);   // a check of a fix has no screens

        public ValueTask<Result<ReadOnlyMemory<byte>?>> Picture(BoardCardId card, ProofSide side, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(_pictures.TryGetValue(side, out var png) ? png : default(ReadOnlyMemory<byte>?)));
    }

    private sealed class Launches : ILaunchViews
    {
        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<IReadOnlyList<LaunchRow>>([new LaunchRow(
            _launch, A.FirstItemId, RepoName.From("api"), LaunchMode.Open, AgentId.From("claude-code"), "click", LaunchState.Started, KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null,
            SessionId: null, ReportedSessionId: null, TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null, new LaunchStep(), Sequence: 1)
        { Folder = Folder }]));

        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
