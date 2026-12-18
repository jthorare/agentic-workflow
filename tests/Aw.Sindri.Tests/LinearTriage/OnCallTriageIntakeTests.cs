using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Requests;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Connections;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.LinearTriage;

/// <summary>
/// End-to-end tests for <see cref="OnCallTriageIntake"/> over <see cref="FakeProvider"/> (#5249):
/// baseline skips backlog, matching assignment starts bug-to-pr once, default viewer resolution,
/// duplicate polls ignored, ambiguous repo routes a handback request to Needs You,
/// watched kinds protect cursors while enabled, and rate-limit backs off and recovers without loss.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class OnCallTriageIntakeTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task First_tick_baselines_existing_backlog_and_next_tick_starts_new_assignment_once()
    {
        var provider = new FakeProvider();
        provider.AddLinearIssue(ProviderFixtures.LinearAssigned("iss-old", "ENG-1", "h-1", "usr-joi", "2026-12-18T09:30:00Z"));
        using var harness = await IntakeRig.Create(provider);
        var ct = TestContext.Current.CancellationToken;

        var first = await harness.Intake.Tick(catchUp: false, ct);
        Assert.True(first.IsSuccess);
        Assert.Equal(0, first.Value);
        Assert.Empty(harness.Starter.Started);

        provider.AddLinearIssue(ProviderFixtures.LinearAssigned("iss-new", "ENG-2", "h-2", "usr-joi", "2026-12-18T10:05:00Z"));
        var second = await harness.Intake.Tick(catchUp: false, ct);
        var repeat = await harness.Intake.Tick(catchUp: false, ct);

        Assert.True(second.IsSuccess);
        Assert.Equal(1, second.Value);
        Assert.True(repeat.IsSuccess);
        Assert.Equal(0, repeat.Value);
        var started = Assert.Single(harness.Starter.Started);
        Assert.Equal("bug-to-pr", started.Slug.Value);
        Assert.Contains("ENG-2", started.Trigger, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rate_limited_tick_backs_off_and_catches_up_after_retry_after()
    {
        var provider = new FakeProvider();
        using var harness = await IntakeRig.Create(provider);
        var ct = TestContext.Current.CancellationToken;

        _ = await harness.Intake.Tick(catchUp: false, ct);   // baseline
        provider.AddLinearIssue(ProviderFixtures.LinearAssigned("iss-3", "ENG-3", "h-3", "usr-joi", "2026-12-18T10:10:00Z"));
        provider.RateLimit(times: 1, retryAfter: TimeSpan.FromSeconds(30), HttpStatusCode.BadRequest,
            body: """{"errors":[{"message":"Rate limit exceeded","extensions":{"code":"RATELIMITED"}}]}""");

        var limited = await harness.Intake.Tick(catchUp: false, ct);
        var stillBackedOff = await harness.Intake.Tick(catchUp: false, ct);
        harness.Clock.Advance(TimeSpan.FromSeconds(35));
        var caughtUp = await harness.Intake.Tick(catchUp: true, ct);

        Assert.True(limited.IsSuccess);
        Assert.Equal(0, limited.Value);
        Assert.Equal(0, stillBackedOff.Value);
        Assert.True(caughtUp.IsSuccess);
        Assert.Equal(1, caughtUp.Value);
        _ = Assert.Single(harness.Starter.Started);
    }

    [Fact]
    public async Task Omitted_assignee_defaults_to_polled_linear_viewer_and_ambiguous_repo_escalates_to_needs_you()
    {
        var provider = new FakeProvider();
        provider.SetLinearViewer("usr-joi");
        var multiRepoProfile = new SindriProfile(
            SchemaVersion: 1,
            User: "owner",
            Tenant: "local",
            Repos: [new RepoEntry("acme/api", "/tmp/acme-api"), new RepoEntry("acme/web", "/tmp/acme-web")],
            Boards: new BoardSettings(Triage: new BoardTriageSettings(
                Enabled: true,
                Connection: "linear:work",
                Assignee: null,
                BugLabel: "lbl-bug",
                DefaultRepo: null)));
        using var harness = await IntakeRig.Create(provider, multiRepoProfile);
        var ct = TestContext.Current.CancellationToken;
        var grant = await harness.AcquireGrant();

        _ = await harness.Intake.Tick(catchUp: false, ct, grant);   // baseline
        provider.AddLinearIssue(ProviderFixtures.LinearAssigned("iss-ambig", "ENG-77", "h-77", "usr-joi", "2026-12-18T10:12:00Z"));

        var first = await harness.Intake.Tick(catchUp: false, ct, grant);
        var repeat = await harness.Intake.Tick(catchUp: false, ct, grant);

        Assert.True(first.IsSuccess);
        Assert.Equal(0, first.Value);
        Assert.True(repeat.IsSuccess);
        Assert.Empty(harness.Starter.Started);

        var events = await harness.Slice.Store.ReadAfter(0, 20, ct);
        var filedEvent = Assert.Single(events.Value, e => string.Equals(e.Envelope.Type, EventTypes.RequestFiled, StringComparison.Ordinal));
        var payload = harness.Slice.Events.Payload<RequestFiled>(filedEvent).Value;
        Assert.Equal(RequestKind.Handback, payload.Kind);
        Assert.Contains("ENG-77", payload.Text, StringComparison.Ordinal);
        Assert.Contains("ambiguous_repo", payload.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Watched_kinds_preserves_cursors_while_enabled_and_releases_them_when_disabled()
    {
        var provider = new FakeProvider();
        using var enabled = await IntakeRig.Create(provider);
        var disabledProfile = new SindriProfile(
            SchemaVersion: 1,
            User: "owner",
            Tenant: "local",
            Repos: [new RepoEntry("acme/api", "/tmp/acme-api")],
            Boards: new BoardSettings(Triage: new BoardTriageSettings(Enabled: false)));
        using var disabled = await IntakeRig.Create(provider, disabledProfile);
        var ct = TestContext.Current.CancellationToken;

        var activeKinds = await enabled.Intake.WatchedKinds(ct);
        var inactiveKinds = await disabled.Intake.WatchedKinds(ct);

        Assert.Equal(
            [EventKind.LinearIssueAssigned.Key, EventKind.LinearIssueLabeled.Key],
            activeKinds.Select(static k => k.KindKey),
            StringComparer.Ordinal);
        Assert.Empty(inactiveKinds);
    }

    private sealed class IntakeRig : IDisposable
    {
        private readonly PollerHarness _poller;

        internal FakeTimeProvider Clock { get; }

        internal SliceHarness Slice { get; } = new();

        internal LinearTriageFakes.RecordingGraphStarter Starter { get; } = new();

        internal OnCallTriageIntake Intake { get; }

        private IntakeRig(FakeProvider provider, FakeTimeProvider clock, InMemoryWorkflowStore workflows, SindriProfile profile)
        {
            Clock = clock;
            _poller = PollerHarness.For("linear", provider);
            var store = new LinearTriageFakes.MemoryTriageStore();
            var escalator = new OnCallEscalator(Slice.Store, Slice.Events, Slice.Ids, new PassThroughScrubber());
            var runtime = new OnCallIntakeRuntime(new FixedProfile(profile), store, workflows, Starter, clock, escalator);
            Intake = new OnCallTriageIntake(new SingleConnection(_poller.Connection), [_poller.Poller], new MemoryCursors(), runtime);
        }

        internal static async Task<IntakeRig> Create(FakeProvider provider, SindriProfile? profile = null)
        {
            var clock = new FakeTimeProvider(_now);
            return new IntakeRig(provider, clock, await LinearTriageFakes.ActiveBugToPr(clock), profile ?? _defaultProfile);
        }

        internal Task<LeaseGrant> AcquireGrant() => Slice.HoldLease();

        public void Dispose() => _poller.Dispose();

        private static readonly SindriProfile _defaultProfile = new(
            SchemaVersion: 1,
            User: "owner",
            Tenant: "local",
            Repos: [new RepoEntry("acme/api", "/tmp/acme-api")],
            Boards: new BoardSettings(Triage: new BoardTriageSettings(
                Enabled: true,
                Connection: "linear:work",
                Assignee: "usr-joi",
                BugLabel: "lbl-bug",
                DefaultRepo: "acme/api")));
    }

    private sealed class FixedProfile(SindriProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<LoadedProfile?>>(new LoadedProfile(profile, ProfileHash.From(new string('c', 64)), "/tmp/profile.yaml"));
    }

    private sealed class SingleConnection(Connection connection) : IConnectionStore
    {
        public ValueTask<Result<IReadOnlyList<Connection>>> List(CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<IReadOnlyList<Connection>>([connection]));

        public ValueTask<Result<Connection>> Get(ConnectionName name, CancellationToken cancellationToken) => ValueTask.FromResult<Result<Connection>>(connection);

        public ValueTask<Result<Unit>> Insert(Connection connection, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<Unit>> Upsert(Connection connection, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<Unit>> Update(Connection connection, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Remove(ConnectionName name, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<Connection>> Rename(ConnectionName from, ConnectionName to, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class MemoryCursors : IPollCursors
    {
        private readonly Dictionary<(ConnectionName, string), PollCursor> _cursors = [];

        public ValueTask<Result<PollCursor?>> Get(ConnectionName connection, EventKind kind, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<PollCursor?>>(_cursors.GetValueOrDefault((connection, kind.Key)));

        public ValueTask<Result<IReadOnlyList<PollCursor>>> List(CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<IReadOnlyList<PollCursor>>([.. _cursors.Values]));

        public ValueTask<Result<Unit>> Save(PollCursor cursor, CancellationToken cancellationToken)
        {
            _cursors[(cursor.Connection, cursor.Kind.Key)] = cursor;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }
    }
}
