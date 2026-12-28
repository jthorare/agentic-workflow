using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Boards;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>A card's repair is proved by its frozen check on two commits, and the proof belongs to that check and that commit (issue 7049).</summary>
[Lane(TestLane.Unit)]
public sealed class ProveFixTests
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
    public async Task A_repair_that_works_is_fixed_and_the_proof_names_its_check_and_commit()
    {
        var card = await Card();
        var hash = (await Freeze(card, Script)).Value.Hash;

        var proof = (await Prove(card)).Value.Proof;

        Assert.Equal((ProofVerdict.Fixed, hash, _old, _new), (proof.Verdict, proof.CheckHash, proof.OldCommit, proof.NewCommit));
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
        _commits.Head = null;
        Assert.Equal(ProofAge.CommitUnknown, (await Read(card)).Value.Age);
        _commits.Head = _new;
        Assert.False((await Freeze(card, Script)).Value.Changed);
        Assert.Equal(ProofAge.Current, (await Read(card)).Value.Age);
        Assert.True((await Freeze(card, Script + " ")).Value.Changed);
        Assert.Equal(ProofAge.CheckChanged, (await Read(card)).Value.Age);
    }

    [Fact]
    public async Task A_check_handed_in_while_the_runs_go_on_makes_the_proof_out_of_date()
    {
        var card = await Card();
        var first = (await Freeze(card, Script)).Value.Hash;
        _checks.Before = () => _store.Held = FrozenProofCheck.Of(card, Script + " ", KnownInstants.Epoch, "agent");

        var proof = (await Prove(card)).Value.Proof;

        Assert.Equal(first, proof.CheckHash);
        Assert.All(_checks.Scripts, static s => Assert.Equal(Script, s));
        Assert.Equal(ProofAge.CheckChanged, (await Read(card)).Value.Age);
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
        Assert.Equal(ProofAge.Current, (await Read(card)).Value.Age);
        Stored(_next, proof.At.AddMinutes(1));
        Assert.Equal(ProofAge.CommitChanged, (await Read(card)).Value.Age);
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
        new ProveFixService(_rig.H.Cards(), Places(), new ProofCommitPairs(_commits, Pulls()), new ProofRunner(_apps, _checks, new FakeJobContextAccessor()), _store, _rig.H.Boards.Slice.Callers, _rig.H.Boards.Slice.Clock).Handle(new ProveFixRequest(card.Value, old), Token);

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
        private readonly List<FixProof> _proofs = [];
        private int _starts;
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

        public ValueTask<Result<ProofHistory>> History(BoardCardId card, CancellationToken cancellationToken) => ValueTask.FromResult<Result<ProofHistory>>(new ProofHistory([.. _proofs], _starts));

        public ValueTask<Result<Unit>> Add(FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures, CancellationToken cancellationToken)
        {
            _proofs.Add(proof);
            foreach (var (side, png) in pictures)
            {
                _pictures[side] = png;
            }

            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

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
