using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Records;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.LinearIssues;

/// <summary>What one read of the Linear list costs over the host's own composition and a real record store, with GitHub, Slack and Linear connected: it looks up no sign-in and doesn't read the projects, and it answers what the store holds.</summary>
[Lane(TestLane.Integration)]
public sealed class LinearListReadCostTests : IAsyncLifetime
{
    private const string AllSources = """{"sources":{"github":{"repos":["example/web"],"token":"env:GH_KEY"},"linear":{"teams":["ENG"],"token":"env:LINEAR_KEY"},"slack":{"channels":[{"id":"C0001GEN","name":"eng"}],"token":"env:SLACK_KEY"}}}""";
    private const string NoLinear = """{"sources":{"github":{"repos":["example/web"],"token":"env:GH_KEY"}}}""";
    private const string ProjectId = "00000000-0000-4000-8000-0000000000b1";
    private static readonly DateTimeOffset _synced = RecordSamples.Now.AddMinutes(5);

    private readonly string _home = Directory.CreateTempSubdirectory("linear-list-cost-").FullName;
    private readonly SlowSecretPointers _secrets = new();
    private readonly SliceHarness _slice = new();
    private ServiceProvider _provider = null!;
    private CountingRecordStore _records = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        string? Environment(string name) => string.Equals(name, "AW_STATE_DIR", StringComparison.Ordinal) || string.Equals(name, "AW_SINDRI_HOME", StringComparison.Ordinal) ? _home : null;
        var services = Composition.Compose(new ServiceCollection(), Environment, new FakeTimeProvider(RecordSamples.Now))
            .AddSingleton<ISecretPointers>(_secrets)
            .AddSingleton<IConnectionStore>(new InMemoryConnectionStore())
            .AddSingleton<IConnectionSecrets>(new FakeConnectionSecrets());
        var store = services.Last(static d => d.ServiceType == typeof(IRecordStore)).ImplementationType;
        Assert.NotNull(store);
        _ = services.AddSingleton(sp => CountingRecordStore.Over((IRecordStore)ActivatorUtilities.CreateInstance(sp, store)))
            .AddSingleton<IRecordStore>(static sp => sp.GetRequiredService<CountingRecordStore>().Proxy);
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false, ValidateScopes = true });
        _records = _provider.GetRequiredService<CountingRecordStore>();
        await Seed();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_home, recursive: true);
    }

    // why: what a finished tick leaves behind: who the key belongs to, one project, and how the issue feed ended
    private async Task Seed()
    {
        var identity = await _provider.GetRequiredService<ISourceIdentityStore>().Write(new SourceIdentity(LinearSourceIds.Identity, LinearSourceIds.UserRef(LinearSideSamples.Ada), "Ada Example", RecordSamples.Now), Token);
        Assert.True(identity.IsSuccess);
        var project = RecordSamples.Record("linear:project/" + ProjectId, source: LinearSourceIds.Projects) with { Kind = RecordKind.Project, Title = "Launch", Audience = AudienceKey.From("linear:ENG") };
        await Commit(LinearSourceIds.Projects, RecordSamples.Write(project, "words"));
        await Commit(LinearSourceIds.Issues);
        Assert.True((await _records.Proxy.RecordOutcome(LinearSourceIds.Issues, new SyncOutcome(_synced, Code: null), Token)).IsSuccess);
    }

    private Task SeedIssue()
    {
        var fields = LinearSideSamples.Fields(LinearSideSamples.Ada, LinearSideSamples.Todo) with { ProjectId = ExternalId.From(ProjectId) };
        var write = LinearSideSamples.Write(LinearSideSamples.Rows(fields));
        return Commit(LinearSourceIds.Issues, write with { Record = write.Record with { Audience = AudienceKey.From("linear:ENG") } });
    }

    private async Task Commit(SourceId source, params RecordWrite[] writes)
    {
        var committed = await _records.Proxy.Commit(RecordSamples.Batch(source, 1, writes), Token);
        Assert.True(committed.IsSuccess, committed.IsError ? committed.Error.ToString() : null);
    }

    private async Task<ListLinearIssuesResponse> List(string context = AllSources)
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", _home)], Context: JsonDocument.Parse(context).RootElement.Clone());
        var profiles = new InMemoryProfiles { Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml") };
        _ = await profiles.Save(profiles.Live.Value, Token);
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        await using var scope = _provider.CreateAsyncScope();
        var facts = new ContextLinearIssueFacts(new LinearScopes(profiles, _slice.Callers), scope.ServiceProvider.GetRequiredService<IContextEngine>());
        var clock = Stopwatch.StartNew();
        var listed = await new ListLinearIssuesService(facts, new FakeLinearItemLinks()).Handle(new ListLinearIssuesRequest(), Token);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture, $"one list read: {clock.ElapsedMilliseconds} ms, {_secrets.Lookups} sign-in lookups, {_records.ProjectReads} reads of the projects"));
        Assert.True(listed.IsSuccess, listed.IsError ? listed.Error.ToString() : null);
        return listed.Value;
    }

    [Fact]
    public async Task An_empty_list_looks_up_no_sign_in_and_reads_no_projects()
    {
        var response = await List();

        Assert.True(response.Connected);
        Expect.Equal(new LinearPersonView("user-ada", "Ada Example"), response.Viewer);
        Expect.Equal(new LinearFeedView("ok", _synced, Code: null, Reread: null), response.Feed);
        Assert.Empty(response.Rows);
        Expect.Equal((0, 0), (_secrets.Lookups, _records.ProjectReads));
    }

    [Fact]
    public async Task A_list_with_an_issue_in_a_project_names_the_project_and_still_looks_up_no_sign_in_and_reads_no_projects()
    {
        await SeedIssue();

        var row = Assert.Single((await List()).Rows);

        Expect.Equal("ENG-1", row.Key);
        Expect.Equal(new LinearNamedView(ProjectId, "Launch"), row.Project);
        Expect.Equal((0, 0), (_secrets.Lookups, _records.ProjectReads));
    }

    [Fact]
    public async Task Without_a_linear_source_the_list_is_not_connected_and_looks_up_no_sign_in()
    {
        var response = await List(NoLinear);

        Assert.False(response.Connected);
        Assert.Null(response.Viewer);
        Expect.Equal((0, 0), (_secrets.Lookups, _records.ProjectReads));
    }
}
