using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The board names a repo whose pull requests Sindri does not read because the forge does not list its host (issue 6876).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardPullsSkippedTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_host_missing_from_the_list_is_named_with_the_repo_and_the_setting() =>
        Assert.Equal(
            "workflow.forge.hosts does not list the host of widgets (forge.test), so Sindri does not look for pull requests from branches there. Fix: add forge.test to workflow.forge.hosts in profile.yaml.",
            (await Compose(new ForgeSettings(Adapter: "file", Hosts: ["other.test"]), "acme/widgets")).PullsSkipped);

    [Fact]
    public async Task A_connected_github_with_no_adapter_is_named_too() =>
        Assert.Equal(
            "The connected GitHub reads github.com only, so Sindri does not look for pull requests from the branches of widgets (forge.test). Fix: for a GitHub server, set workflow.forge.adapter to github and workflow.forge.hosts to forge.test in profile.yaml.",
            (await Compose(forge: null, "Acme/Widgets", connected: true)).PullsSkipped);

    [Theory]
    [InlineData("forge.test", "acme/widgets")]   // listed
    [InlineData("other.test", "acme/other")]     // another board's repo
    public async Task A_listed_host_or_another_repo_says_nothing(string listed, string repo) =>
        Assert.Null((await Compose(new ForgeSettings(Adapter: "file", Hosts: [listed]), repo)).PullsSkipped);

    [Fact]
    public async Task A_checkout_with_no_origin_stays_quiet() =>
        Assert.Null((await Compose(new ForgeSettings(Adapter: "file", Hosts: ["other.test"]), "acme/local")).PullsSkipped);

    // the profile has two repos: 'widgets', cloned from forge.test, and 'local', with no origin
    private async Task<ComposedBoard> Compose(ForgeSettings? forge, string repo, bool connected = false)
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("widgets", "/work/widgets"), new RepoEntry("local", "/work/local")],
            Workflow: forge is null ? null : new WorkflowSettings(Forge: forge));
        _h.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo", "Done"], repo));
        _ = _facts.With(new ReviewFactsSnapshot([], new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));
        var connections = new InMemoryConnectionStore();
        if (connected)
        {
            _ = (await connections.Insert(ConnectionSamples.Oauth(ConnectionSamples.Name("github", "work")), Token)).Value;
        }

        var sources = new BoardLiveSources(new FakeFleetStates(), new InMemorySessionSnapshot(), new Origins(), Forge: new EffectiveForge(_h.Slice.Profiles, connections, new FakeTimeProvider()));
        return (await new OpenPrBoardComposer(_h.Views, _facts, new NoSummaries(), _h.Slice.Profiles, _h.Slice.Clock, sources).Compose(_board, Token)).Value!;
    }

    private sealed class Origins : IRepoOrigins
    {
        public PullRepo? Of(string path) => path == "/work/widgets" ? new PullRepo("forge.test", "acme", "widgets") : null;
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
