using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The board reads and 'board create' over an in-memory ledger and views (issue 5044), with a profile of two repos: 'agentic-workflow' at <see cref="Aw"/> (origin
/// JThorare/Agentic-Workflow over ssh) and 'web' at <see cref="Web"/> (origin jthorare/web over https). The lease is held unless a test starts it without one.
/// </summary>
internal sealed class BoardsHarness
{
    internal const string Aw = "/work/agentic-workflow";
    internal const string Web = "/work/web";
    internal const string AwBoard = "repo:jthorare:agentic-workflow";
    internal const string WebBoard = "repo:jthorare:web";

    private readonly FakeReviewFacts _facts = new();

    internal ViewsHarness Views { get; } = new();

    internal SliceHarness Slice => Views.Slice;

    /// <summary>The checkouts and their origins.</summary>
    internal FakeRepoScanTree Tree { get; } = new FakeRepoScanTree("/work").Checkout(Aw, "git@github.com:JThorare/Agentic-Workflow.git").Checkout(Web, "https://github.com/jthorare/web.git");

    /// <summary>What one process knows of the default boards; a restart is <see cref="Restart"/>.</summary>
    internal DefaultBoardsSeen Seen { get; private set; } = new();

    internal static async Task<BoardsHarness> Start(bool lease = true, params RepoEntry[] repos)
    {
        var h = new BoardsHarness();
        h.Profile(repos.Length == 0 ? [new RepoEntry("agentic-workflow", Aw), new RepoEntry("web", Web)] : repos);
        if (lease)
        {
            _ = await h.Slice.HoldLease();
        }

        return h;
    }

    internal void Profile(params RepoEntry[] repos)
    {
        var profile = new SindriProfile(1, "thor", Repos: repos, Review: new PrReviewSettings(Login: "thor"));
        Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
    }

    /// <summary>A new process: nothing is remembered but the ledger and the views.</summary>
    internal void Restart() => Seen = new DefaultBoardsSeen();

    /// <summary>The open PRs the radar reads.</summary>
    internal void Open(params ReviewPull[] pulls) =>
        _ = _facts.With(new ReviewFactsSnapshot(pulls, new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

    /// <summary>Folds every recorded event into the views, as the projector does a moment after an append.</summary>
    internal Task CatchUp() => Views.Apply(Slice.Store.Events);

    internal IReadOnlyList<BoardCreated> Created() =>
        [.. Slice.Store.Events.Where(static e => string.Equals(e.Envelope.Type, EventTypes.BoardCreated, StringComparison.Ordinal)).Select(e => Slice.Events.Payload<BoardCreated>(e).Value)];

    internal GetBoardsService Reads() => new(
        Views.Views, new BoardReading(Views.Views, new OpenPrBoardComposer(Views.Views, _facts, new NoSummaries(), Slice.Profiles, Slice.Clock, new BoardLiveSources(new FakeFleetStates(), new InMemorySessionSnapshot())), new CardStatuses(new InMemorySessionSnapshot(), Slice.Clock)),
        new DefaultBoards(Repos(), Writer(), Views.Progress, Seen), Views.Progress,
        new FixedCallerContextAccessor(A.Caller().Human().Build()));

    internal CreateBoardService Create() => new(Views.Views, Repos(), Writer(), new PassThroughScrubber(), Slice.Callers, Slice.Ids);

    private BoardRepos Repos() => new(Slice.Profiles, Tree, Slice.Clock, Seen);

    private BoardWriter Writer() => new(Slice.Store, Slice.Held, Slice.Events);

    /// <summary>The board as a read composes it.</summary>
    internal async Task<ComposedBoard> Compose(BoardRow board) =>
        (await new OpenPrBoardComposer(Views.Views, _facts, new NoSummaries(), Slice.Profiles, Slice.Clock, new BoardLiveSources(new FakeFleetStates(), new InMemorySessionSnapshot()))
            .Compose(board, TestContext.Current.CancellationToken)).Value!;

    internal IDisposable Human() => Slice.Callers.Enter(A.Caller().Human().Build());

    internal IDisposable Mate() => Slice.Callers.Enter(A.Caller().Mate().Build());

    internal IDisposable Session() => Slice.Callers.Enter(A.Caller().Session().Build());

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<IReadOnlyDictionary<ReviewPullRef, ReviewSummary>>> ReadMany(IReadOnlyDictionary<ReviewPullRef, string> heads, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<IReadOnlyDictionary<ReviewPullRef, ReviewSummary>>(new Dictionary<ReviewPullRef, ReviewSummary>()));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
