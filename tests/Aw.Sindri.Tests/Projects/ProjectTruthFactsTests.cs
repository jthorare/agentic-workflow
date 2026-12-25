using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.TruthSources;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.ProjectFacts;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Projects;

/// <summary>Projects truth facts (issue 3849): running agents match by owner/name and summaries are read once per page.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectTruthFactsTests
{
    private readonly ViewsHarness _v = new();
    private readonly FakeGitHubAccount _account = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReviewPull Pull(string repo, int number, string sha) =>
        new(repo, number, $"PR {number.ToString(CultureInfo.InvariantCulture)}", "sam", Draft: false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, sha, [], [], ReviewersRead: true, [], $"https://github.com/{repo}/pull/{number.ToString(CultureInfo.InvariantCulture)}");

    private static LoadedProfile ProfileWithRepos(params RepoEntry[] repos)
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "ada", Repos: repos)).Value;
        return new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
    }

    private static ObservedSession RunningSession(string repoName) =>
        new(new SessionRef(AgentId.From("claude"), SessionId.From("aaaaaaaa-0000-4000-8000-000000000001")), Pid: 100, StartTicks: 1, SessionState.Running, StateSource.Hook, KnownInstants.Epoch)
        {
            Repo = RepoName.From(repoName),
        };

    [Fact]
    public async Task Running_agents_match_on_owner_and_name_so_two_repos_with_the_same_short_name_do_not_collide()
    {
        _ = (await _v.Views.Open(ViewSchema.Version, Token)).Value;
        var sessions = new InMemorySessionSnapshot();
        sessions.Publish(new SessionSnapshot([RunningSession("app")], [], [], KnownInstants.Epoch));
        var profiles = new FixedProfile(ProfileWithRepos(new RepoEntry("app", "/work/o2-app")));
        var tree = new FakeRepoScanTree("/work").Checkout("/work/o2-app", "https://github.com/o2/app.git");
        var reviews = new FakeReviewFacts().With(new ReviewFactsSnapshot([], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));
        var facts = new SindriProjectTruthFacts(reviews, new BatchSummaries(), _v.Views, sessions, profiles, _account, new CheckoutOrigins(tree, TimeProvider.System));

        var read = (await facts.Read(new ProjectSources(["o1/app", "o2/app"], []), Token)).Value;

        var firstProject = ProjectTruths.Build(new ProjectTruthInputs(new ProjectSources(["o1/app"], []), read));
        var secondProject = ProjectTruths.Build(new ProjectTruthInputs(new ProjectSources(["o2/app"], []), read));
        Assert.Equal((0, 1), (firstProject.RunningAgents, secondProject.RunningAgents));
    }

    [Fact]
    public async Task A_page_with_several_prs_reads_the_summaries_in_one_batch_not_once_per_pr()
    {
        _ = (await _v.Views.Open(ViewSchema.Version, Token)).Value;
        var summaries = new BatchSummaries();
        var s1 = new ReviewSummary("1111111", ReviewCi.Fail, 1, KnownInstants.Epoch);
        var s2 = new ReviewSummary("2222222", ReviewCi.Pass, 0, KnownInstants.Epoch);
        var s3 = new ReviewSummary("3333333", ReviewCi.Pass, 0, KnownInstants.Epoch);
        summaries.Put(new ReviewPullRef("acme", "api", 1), s1);
        summaries.Put(new ReviewPullRef("acme", "api", 2), s2);
        summaries.Put(new ReviewPullRef("acme", "web", 3), s3);
        var reviews = new FakeReviewFacts().With(new ReviewFactsSnapshot([Pull("acme/api", 1, "1111111"), Pull("acme/api", 2, "2222222"), Pull("acme/web", 3, "3333333")], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));
        var facts = new SindriProjectTruthFacts(reviews, summaries, _v.Views, new InMemorySessionSnapshot(), _v.Slice.Profiles, _account, new CheckoutOrigins(new FakeRepoScanTree("/work"), TimeProvider.System));

        var read = (await facts.Read(new ProjectSources(["acme/api", "acme/web"], []), Token)).Value;

        Assert.Equal((1, 0, 3), (summaries.BatchCalls, summaries.NewestCalls, read.Summaries.Count));
        Assert.Equal((s1, s2, s3), (read.Summaries["acme/api#1"], read.Summaries["acme/api#2"], read.Summaries["acme/web#3"]));
    }

    private sealed class FixedProfile(LoadedProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(profile);
    }

    private sealed class BatchSummaries : IReviewSummaries
    {
        private readonly Dictionary<ReviewPullRef, ReviewSummary> _stored = [];

        internal int BatchCalls { get; private set; }

        internal int NewestCalls { get; private set; }

        internal void Put(ReviewPullRef pull, ReviewSummary summary) => _stored[pull] = summary;

        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(_stored.TryGetValue(pull, out var found) && string.Equals(found.Sha, sha, StringComparison.Ordinal) ? found : null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken)
        {
            NewestCalls++;
            return ValueTask.FromResult(Results.Success(_stored.GetValueOrDefault(pull)));
        }

        public ValueTask<Result<IReadOnlyDictionary<ReviewPullRef, ReviewSummary>>> ReadMany(IReadOnlyDictionary<ReviewPullRef, string> heads, CancellationToken cancellationToken)
        {
            BatchCalls++;
            var found = new Dictionary<ReviewPullRef, ReviewSummary>();
            foreach (var (pull, sha) in heads)
            {
                if (_stored.TryGetValue(pull, out var summary) && string.Equals(summary.Sha, sha, StringComparison.Ordinal))
                {
                    found[pull] = summary;
                }
            }

            return ValueTask.FromResult(Results.Success<IReadOnlyDictionary<ReviewPullRef, ReviewSummary>>(found));
        }

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
