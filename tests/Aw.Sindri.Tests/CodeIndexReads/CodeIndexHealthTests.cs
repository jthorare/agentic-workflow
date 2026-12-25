using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Values;
using Aw.CodeIndex.Testing;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.CodeIndexReads;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Server;
using RepoName = Aw.CodeIndex.Core.Values.RepoName;

namespace Aw.Sindri.Tests.CodeIndexReads;

/// <summary>The code index's rows for GET /status: every approved repo is read, and nothing approved or nothing readable adds no row.</summary>
public sealed class CodeIndexHealthTests
{
    private static readonly CommitSha _old = CommitSha.From(new string('1', 40));
    private static readonly CommitSha _new = CommitSha.From(new string('2', 40));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static CodeIndexHealth Health(FakeCodeIndex index, FakeRepoHeads heads, InMemoryProfiles? live = null) => new(index, new RepoHealths(heads, new InMemoryJobViews(), new NoPauses(), TimeProvider.System, new QueuedClock(TimeProvider.System.GetUtcNow())), live ?? new InMemoryProfiles());

    private static LoadedProfile Approved()
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("demo", "/work/demo"), new RepoEntry("other", "/work/other")]);
        return new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_code_index_that_is_off_adds_no_row_even_for_a_damaged_index_gh6561()
    {
        var index = new FakeCodeIndex().WithDamaged(RepoName.From("demo"));
        var approved = Approved();

        var problems = await Health(index, new FakeRepoHeads()).Problems(approved with { Profile = approved.Profile with { Index = new IndexSettings(Code: new CodeSettings(Enabled: false)) } }, Token);

        Assert.Empty(problems);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Nothing_approved_adds_no_row()
    {
        var problems = await Health(new FakeCodeIndex(), new FakeRepoHeads()).Problems(approved: null, Token);

        Assert.Empty(problems);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_graph_that_is_down_in_an_approved_repo_is_one_row()
    {
        var repo = RepoName.From("demo");
        var index = new FakeCodeIndex().WithIndex(repo, _old).WithGraphUnavailable(repo);
        var heads = new FakeRepoHeads().With(repo, _old, onDefaultBranch: true);

        var problems = await Health(index, heads).Problems(Approved(), Token);

        Assert.Equal(["SND-CODEIDX-008"], problems.Select(static p => p.Code), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_head_past_the_index_is_a_stale_row_and_the_scope_is_every_repo_not_one_callers()
    {
        var repo = RepoName.From("demo");
        var index = new FakeCodeIndex().WithIndex(repo, _old);
        var heads = new FakeRepoHeads().With(repo, _new, onDefaultBranch: true);

        var problems = await Health(index, heads).Problems(Approved(), Token);

        Assert.Equal(["SND-CODEIDX-014"], problems.Select(static p => p.Code), StringComparer.Ordinal);
        Assert.Equal(CallerKind.Service, index.Scopes[0].Caller.Kind);
        Assert.Equal(2, index.Scopes[0].Repos.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_live_only_repo_is_read_and_listed_too_owner_q102_CIX_L59()
    {
        var fresh = RepoName.From("fresh");
        var index = new FakeCodeIndex().WithIndex(fresh, _old);
        var heads = new FakeRepoHeads().With(fresh, _new, onDefaultBranch: true);
        var live = new InMemoryProfiles { Live = new LoadedProfile(new SindriProfile(1, "thor", Repos: [new RepoEntry("fresh", "/work/fresh")]), ProfileHash.From(new string('a', 64)), "/home/profile.yaml") };

        var problems = await Health(index, heads, live).Problems(Approved(), Token);

        Assert.Contains("fresh", index.Scopes[0].Repos.Select(static r => r.Name.Value), StringComparer.Ordinal);
        Assert.Equal(["SND-CODEIDX-014"], problems.Select(static p => p.Code), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_repo_queued_since_serve_started_30_min_ago_is_a_queued_row_on_its_first_read_3482()
    {
        var demo = RepoName.From("demo");
        var other = RepoName.From("other");
        var index = new FakeCodeIndex().WithIndex(other, _old);
        var heads = new FakeRepoHeads().With(demo, _old, onDefaultBranch: true).With(other, _old, onDefaultBranch: true);
        var now = new DateTimeOffset(2026, 11, 13, 12, 0, 0, TimeSpan.Zero);
        var clock = new QueuedClock(now.AddMinutes(-30));
        clock.Seed(["demo", "other"]);
        var health = new CodeIndexHealth(index, new RepoHealths(heads, new InMemoryJobViews(), new NoPauses(), new FixedClock(now), clock), new InMemoryProfiles());

        var problems = await health.Problems(Approved(), Token);

        Assert.Equal(["SND-CODEIDX-013"], problems.Select(static p => p.Code), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cache_serves_repeated_status_reads_within_ttl_and_refreshes_after_expiry()
    {
        var repo = RepoName.From("demo");
        var index = new FakeCodeIndex().WithIndex(repo, _old);
        var heads = new FakeRepoHeads().With(repo, _new, onDefaultBranch: true);
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero));
        var cache = new CodeIndexHealthCache(clock);
        var health = new CodeIndexHealth(index, new RepoHealths(heads, new InMemoryJobViews(), new NoPauses(), clock, new QueuedClock(clock.GetUtcNow())), new InMemoryProfiles(), cache);
        var approved = Approved();

        var first = await health.Problems(approved, Token);
        var second = await health.Problems(approved, Token);
        _ = Assert.Single(index.Scopes);
        Assert.Equal(first.Select(static p => p.Code), second.Select(static p => p.Code), StringComparer.Ordinal);

        clock.Advance(CodeIndexHealthCache.Ttl + TimeSpan.FromSeconds(1));
        _ = await health.Problems(approved, Token);
        Assert.Equal(2, index.Scopes.Count);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
