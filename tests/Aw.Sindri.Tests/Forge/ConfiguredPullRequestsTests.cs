using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Forge;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Forge;

[Lane(TestLane.Integration)]
public sealed class ConfiguredPullRequestsTests : IDisposable
{
    private static readonly PullRepo _repo = new("forge.test", "acme", "widgets");
    private readonly DirectoryInfo _state = Directory.CreateTempSubdirectory("aw-sindri-configured-");

    [Fact]
    public async Task A_profile_with_no_forge_answers_no_forge()
    {
        var pulls = await Configured(forge: null);

        var result = await pulls.Find(new FindPull(_repo, "feature/x", Marker: null), TestContext.Current.CancellationToken);

        Assert.Equal("SND-FORGE-001", result.Error.Code);
    }

    [Fact]
    public async Task No_approved_profile_answers_no_forge_even_when_a_github_connection_exists()
    {
        var store = new InMemoryConnectionStore();
        _ = (await store.Insert(ConnectionSamples.Oauth(ConnectionSamples.Name("github", "work")), TestContext.Current.CancellationToken)).Value;
        var pulls = new ConfiguredPullRequests(new EffectiveForge(new InMemoryProfiles(), store, new FakeTimeProvider()), Environment, new FakeTimeProvider());

        var result = await pulls.Find(new FindPull(_repo, "feature/x", Marker: null), TestContext.Current.CancellationToken);

        Assert.Equal("SND-FORGE-001", result.Error.Code);
    }

    [Fact]
    public async Task The_file_adapter_opens_and_finds_a_pull_request()
    {
        var pulls = await Configured(new ForgeSettings(Adapter: "file", Hosts: ["forge.test"]));
        var ct = TestContext.Current.CancellationToken;

        var opened = await pulls.Open(new OpenPull(_repo, "feature/x", "main", new string('a', 40), "T", "B", Draft: false, "run-1"), ct);
        var found = await pulls.Find(new FindPull(_repo, "feature/x", "run-1"), ct);

        Assert.Equal(opened.Value, found.Value);
    }

    [Fact]
    public async Task A_host_outside_the_profiles_list_is_refused()
    {
        var pulls = await Configured(new ForgeSettings(Adapter: "file", Hosts: ["forge.test"]));

        var result = await pulls.Get("https://elsewhere.test/acme/widgets/pull/1", TestContext.Current.CancellationToken);

        Assert.Equal("SND-FORGE-002", result.Error.Code);
    }

    [Fact]
    public async Task The_github_adapter_takes_exactly_one_host()
    {
        var pulls = await Configured(new ForgeSettings(Adapter: "github", Hosts: ["github.com", "ghe.test"]));

        var result = await pulls.Get("https://github.com/acme/widgets/pull/1", TestContext.Current.CancellationToken);

        Assert.Equal("SND-FORGE-002", result.Error.Code);
    }

    [Fact]
    public async Task A_profile_with_no_forge_falls_back_to_github_when_a_github_connection_exists()
    {
        var store = new InMemoryConnectionStore();
        _ = (await store.Insert(ConnectionSamples.Oauth(ConnectionSamples.Name("github", "work")), TestContext.Current.CancellationToken)).Value;
        var pulls = await Configured(forge: null, store);

        // Asking for a host other than github.com proves the default github.com adapter was built instead of SND-FORGE-001.
        var result = await pulls.Get("https://elsewhere.test/acme/widgets/pull/1", TestContext.Current.CancellationToken);

        Assert.Equal("SND-FORGE-002", result.Error.Code);
    }

    [Fact]
    public async Task A_profile_with_no_forge_and_only_non_github_connections_answers_no_forge()
    {
        var store = new InMemoryConnectionStore();
        _ = (await store.Insert(ConnectionSamples.Oauth(ConnectionSamples.Name("linear", "work")), TestContext.Current.CancellationToken)).Value;
        var pulls = await Configured(forge: null, store);

        var result = await pulls.Get("https://github.com/acme/widgets/pull/1", TestContext.Current.CancellationToken);

        Assert.Equal("SND-FORGE-001", result.Error.Code);
    }

    [Fact]
    public async Task An_expired_github_connection_surfaces_forge_refused_instead_of_no_forge()
    {
        var store = new InMemoryConnectionStore();
        _ = (await store.Insert(ConnectionSamples.Oauth(ConnectionSamples.Name("github", "work"), ConnectionStatus.NeedsSignIn), TestContext.Current.CancellationToken)).Value;
        var pulls = await Configured(forge: null, store);

        var result = await pulls.Get("https://github.com/acme/widgets/pull/1", TestContext.Current.CancellationToken);

        Assert.Equal("SND-FORGE-002", result.Error.Code);
    }

    [Fact]
    public async Task A_connection_store_failure_propagates_instead_of_becoming_no_forge_and_is_not_cached()
    {
        var store = new CountingStore { NextError = SindriErrors.LedgerUnavailable.With("database is locked") };
        var pulls = await Configured(forge: null, store);
        var ct = TestContext.Current.CancellationToken;

        var failed = await pulls.Get("https://github.com/acme/widgets/pull/1", ct);
        Assert.Equal(SindriErrors.LedgerUnavailable.Code, failed.Error.Code);

        store.NextError = null;
        var recovered = await pulls.Get("https://github.com/acme/widgets/pull/1", ct);
        Assert.Equal("SND-FORGE-001", recovered.Error.Code);
        Assert.Equal(2, store.ListCalls);
    }

    [Fact]
    public async Task Repeated_calls_cache_the_connection_presence_check_for_thirty_seconds()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var store = new CountingStore();
        _ = (await store.Insert(ConnectionSamples.Oauth(ConnectionSamples.Name("github", "work")), TestContext.Current.CancellationToken)).Value;
        var pulls = await Configured(forge: null, store, clock);
        var ct = TestContext.Current.CancellationToken;

        for (var i = 0; i < 50; i++)
        {
            var result = await pulls.Get("https://elsewhere.test/acme/widgets/pull/1", ct);
            Assert.Equal("SND-FORGE-002", result.Error.Code);
        }

        Assert.Equal(1, store.ListCalls);

        clock.Advance(TimeSpan.FromSeconds(30));
        _ = await pulls.Get("https://elsewhere.test/acme/widgets/pull/1", ct);
        Assert.Equal(2, store.ListCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task AddPullRequests_composition_answers_no_forge_when_store_has_no_github_and_credentials_return_empty(string? token)
    {
        var ct = TestContext.Current.CancellationToken;
        var profiles = new InMemoryProfiles();
        _ = await profiles.Save(new LoadedProfile(new SindriProfile(1, "thor"), ProfileHash.From(new string('b', 64)), "/home/profile.yaml"), ct);
        await using var provider = Composition.Compose(new ServiceCollection(), Environment, new FakeTimeProvider())
            .AddSingleton<IApprovedProfile>(profiles)
            .AddSingleton<IConnectionStore>(new InMemoryConnectionStore())
            .AddSingleton<IConnectionCredentials>(new StaticCredentials(token))
            .BuildServiceProvider();

        var pulls = provider.GetRequiredService<IPullRequests>();
        var result = await pulls.Get("https://github.com/acme/widgets/pull/1", ct);

        Assert.Equal("SND-FORGE-001", result.Error.Code);
    }

    [Fact]
    public async Task AddPullRequests_composition_activates_github_fallback_and_doctor_when_github_connection_exists()
    {
        var ct = TestContext.Current.CancellationToken;
        var profiles = new InMemoryProfiles();
        _ = await profiles.Save(new LoadedProfile(new SindriProfile(1, "thor"), ProfileHash.From(new string('b', 64)), "/home/profile.yaml"), ct);
        var store = new InMemoryConnectionStore();
        _ = (await store.Insert(ConnectionSamples.Oauth(ConnectionSamples.Name("github", "work")), ct)).Value;
        await using var provider = Composition.Compose(new ServiceCollection(), Environment, new FakeTimeProvider())
            .AddSingleton<IApprovedProfile>(profiles)
            .AddSingleton<IConnectionStore>(store)
            .AddSingleton<IConnectionCredentials>(new StaticCredentials(token: null))
            .BuildServiceProvider();

        var pulls = provider.GetRequiredService<IPullRequests>();
        var result = await pulls.Get("https://elsewhere.test/acme/widgets/pull/1", ct);
        Assert.Equal("SND-FORGE-002", result.Error.Code);

        // With the GitHub row present but token missing/unreadable, forge:credential fails instead of claiming "no forge configured".
        await using var scope = provider.CreateAsyncScope();
        var forgeDoctor = scope.ServiceProvider.GetServices<IDoctorChecks>().OfType<ForgeDoctorChecks>().Single();
        var check = Assert.Single(await forgeDoctor.Run(ct));
        Assert.Equal(CheckState.Fail, check.State);
    }

    public void Dispose() => _state.Delete(recursive: true);

    private string? Environment(string name) => string.Equals(name, "AW_STATE_DIR", StringComparison.Ordinal) || string.Equals(name, "AW_SINDRI_HOME", StringComparison.Ordinal) ? _state.FullName : null;

    private async Task<ConfiguredPullRequests> Configured(ForgeSettings? forge, IConnectionStore? store = null, TimeProvider? clock = null)
    {
        var profiles = new InMemoryProfiles();
        var profile = new SindriProfile(1, "thor", Workflow: forge is null ? null : new WorkflowSettings(Forge: forge));
        _ = await profiles.Save(new LoadedProfile(profile, ProfileHash.From(new string('b', 64)), "/home/profile.yaml"), TestContext.Current.CancellationToken);
        var time = clock ?? new FakeTimeProvider(KnownInstants.Epoch);
        return new ConfiguredPullRequests(new EffectiveForge(profiles, store, time), Environment, time);
    }

    private sealed class StaticCredentials(string? token) : IConnectionCredentials
    {
        public string? TokenFor(string preset, string? profilePointer) => string.Equals(preset, "github", StringComparison.Ordinal) ? token : null;

        public string? TokenOf(Connection connection) => token;
    }

    private sealed class CountingStore : IConnectionStore
    {
        private readonly InMemoryConnectionStore _inner = new();

        public int ListCalls { get; private set; }

        public Error? NextError { get; set; }

        public ValueTask<Result<Connection>> Get(ConnectionName name, CancellationToken cancellationToken) => _inner.Get(name, cancellationToken);

        public ValueTask<Result<IReadOnlyList<Connection>>> List(CancellationToken cancellationToken)
        {
            ListCalls++;
            return NextError is { } error
                ? ValueTask.FromResult(Results.Failure<IReadOnlyList<Connection>>(error))
                : _inner.List(cancellationToken);
        }

        public ValueTask<Result<Unit>> Upsert(Connection connection, CancellationToken cancellationToken) => _inner.Upsert(connection, cancellationToken);

        public ValueTask<Result<Unit>> Insert(Connection connection, CancellationToken cancellationToken) => _inner.Insert(connection, cancellationToken);

        public ValueTask<Result<Unit>> Update(Connection connection, CancellationToken cancellationToken) => _inner.Update(connection, cancellationToken);

        public ValueTask<Result<bool>> Remove(ConnectionName name, CancellationToken cancellationToken) => _inner.Remove(name, cancellationToken);
    }
}
