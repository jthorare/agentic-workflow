using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Requests;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Connections;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.LinearTriage;

/// <summary>
/// End-to-end tests for <see cref="OnCallTriageIntake"/> over <see cref="FakeProvider"/> (#5249):
/// baseline skips backlog per event kind, dedicated on-call cursors never starve workflow triggers,
/// poll intervalSeconds is respected, matching assignment + Bug label starts bug-to-pr at most once,
/// default viewer resolution, ambiguous repo escalates idempotently to Needs You, and rate-limit recovers without loss.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class OnCallTriageIntakeTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(PollSettings.DefaultIntervalSeconds);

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
        harness.Clock.Advance(_interval);
        var second = await harness.Intake.Tick(catchUp: false, ct);
        harness.Clock.Advance(_interval);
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
        harness.Clock.Advance(_interval);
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
        using var harness = await IntakeRig.Create(provider, MultiRepoProfile());
        var ct = TestContext.Current.CancellationToken;
        var grant = await harness.AcquireGrant();

        _ = await harness.Intake.Tick(catchUp: false, ct, grant);   // baseline
        harness.Clock.Advance(_interval);
        provider.AddLinearIssue(ProviderFixtures.LinearAssigned("iss-ambig", "ENG-77", "h-77", "usr-joi", "2026-12-18T10:12:00Z"));

        var first = await harness.Intake.Tick(catchUp: false, ct, grant);
        harness.Clock.Advance(_interval);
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
    public async Task Watched_kinds_preserves_namespaced_oncall_cursors_while_enabled_and_releases_when_disabled()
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
            [OnCallTriageIntake.CursorKind(EventKind.LinearIssueAssigned).Key, OnCallTriageIntake.CursorKind(EventKind.LinearIssueLabeled).Key],
            activeKinds.Select(static k => k.KindKey),
            StringComparer.Ordinal);
        Assert.Empty(inactiveKinds);
    }

    [Fact]
    public async Task Dedicated_oncall_cursors_leave_workflow_cursors_untouched_and_respect_interval_seconds()
    {
        var provider = new FakeProvider();
        using var harness = await IntakeRig.Create(provider);
        var ct = TestContext.Current.CancellationToken;
        var workflowCursor = new PollCursor(harness.ConnectionName, EventKind.LinearIssueAssigned, "2026-12-18T08:00:00Z", _now, _now, BackoffUntil: null, Failures: 0);
        _ = await harness.Cursors.Save(workflowCursor, ct);

        _ = await harness.Intake.Tick(catchUp: false, ct);
        var afterBaselineRequests = provider.Requests.Count;

        harness.Clock.Advance(TimeSpan.FromSeconds(30));
        _ = await harness.Intake.Tick(catchUp: false, ct);
        Assert.Equal(afterBaselineRequests, provider.Requests.Count);

        var untouchedWorkflow = (await harness.Cursors.Get(harness.ConnectionName, EventKind.LinearIssueAssigned, ct)).Value;
        var onCallCursor = (await harness.Cursors.Get(harness.ConnectionName, OnCallTriageIntake.CursorKind(EventKind.LinearIssueAssigned), ct)).Value;
        Assert.NotNull(untouchedWorkflow);
        Assert.Equal("2026-12-18T08:00:00Z", untouchedWorkflow.Value);
        Assert.NotNull(onCallCursor?.Value);
    }

    [Fact]
    public async Task Existing_baseline_and_workflow_cursor_never_storm_unbaselined_event_kind_or_stale_events()
    {
        var provider = new FakeProvider();
        provider.AddLinearIssue(LinearAssignedAndLabeled("iss-old", "ENG-9", "h-9a", "h-9b", "usr-joi", "2026-12-18T09:30:00Z", "2026-12-18T09:31:00Z"));
        using var harness = await IntakeRig.Create(provider);
        var ct = TestContext.Current.CancellationToken;
        _ = await harness.Store.MarkOnCallBaseline(_now, ct);
        _ = await harness.Cursors.Save(new PollCursor(harness.ConnectionName, EventKind.LinearIssueLabeled, "2026-12-18T08:00:00Z", _now, _now, BackoffUntil: null, Failures: 0), ct);

        var first = await harness.Intake.Tick(catchUp: false, ct);
        Assert.True(first.IsSuccess);
        Assert.Equal(0, first.Value);
        Assert.Empty(harness.Starter.Started);

        // Even if a stale event predating OnCallBaselineAt arrives after baselining, it must be skipped.
        provider.AddLinearIssue(ProviderFixtures.LinearAssigned("iss-stale", "ENG-10", "h-10", "usr-joi", "2026-12-18T09:55:00Z"));
        harness.Clock.Advance(_interval);
        var second = await harness.Intake.Tick(catchUp: false, ct);

        Assert.True(second.IsSuccess);
        Assert.Equal(0, second.Value);
        Assert.Empty(harness.Starter.Started);
    }

    [Fact]
    public async Task Assign_and_bug_label_in_same_poll_window_starts_bug_to_pr_at_most_once()
    {
        var provider = new FakeProvider();
        using var harness = await IntakeRig.Create(provider);
        var ct = TestContext.Current.CancellationToken;

        _ = await harness.Intake.Tick(catchUp: false, ct);   // baseline both kinds
        harness.Clock.Advance(_interval);
        provider.AddLinearIssue(LinearAssignedAndLabeled("iss-both", "ENG-50", "h-50a", "h-50b", "usr-joi", "2026-12-18T10:05:00Z", "2026-12-18T10:05:05Z"));

        var ran = await harness.Intake.Tick(catchUp: false, ct);

        Assert.True(ran.IsSuccess);
        Assert.Equal(1, ran.Value);
        var started = Assert.Single(harness.Starter.Started);
        Assert.Contains("ENG-50", started.Trigger, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Escalation_retry_after_delivery_store_failure_does_not_duplicate_needs_you_request()
    {
        var provider = new FakeProvider();
        provider.SetLinearViewer("usr-joi");
        var flakyStore = new FailOnceDeliveryStore(new LinearTriageFakes.MemoryTriageStore());
        using var harness = await IntakeRig.Create(provider, MultiRepoProfile(), flakyStore);
        var ct = TestContext.Current.CancellationToken;
        var grant = await harness.AcquireGrant();

        _ = await harness.Intake.Tick(catchUp: false, ct, grant);   // baseline
        harness.Clock.Advance(_interval);
        provider.AddLinearIssue(ProviderFixtures.LinearAssigned("iss-88", "ENG-88", "h-88", "usr-joi", "2026-12-18T10:12:00Z"));

        var failed = await harness.Intake.Tick(catchUp: false, ct, grant);
        Assert.True(failed.IsError);

        harness.Clock.Advance(TimeSpan.FromMinutes(2));
        var retried = await harness.Intake.Tick(catchUp: true, ct, grant);
        Assert.True(retried.IsSuccess);

        var events = await harness.Slice.Store.ReadAfter(0, 20, ct);
        _ = Assert.Single(events.Value, e => string.Equals(e.Envelope.Type, EventTypes.RequestFiled, StringComparison.Ordinal));
    }

    private static SindriProfile MultiRepoProfile() => new(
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

    private static string LinearAssignedAndLabeled(
        string issueId,
        string identifier,
        string assignHistoryId,
        string labelHistoryId,
        string toAssigneeId,
        string assignedAt,
        string labeledAt) =>
        $$$"""
        {"id":"{{{issueId}}}","identifier":"{{{identifier}}}","title":"Crash on checkout","description":"Repro steps","url":"https://linear.app/acme/issue/{{{identifier}}}","createdAt":"2025-01-01T00:00:00Z","team":{"id":"team-eng","key":"ENG","name":"Engineering"},"assignee":{"id":"{{{toAssigneeId}}}","name":"Joi"},"state":{"id":"st-triage","name":"Triage","type":"triage"},"labels":{"nodes":[{"id":"lbl-bug","name":"Bug"}]},"history":{"nodes":[{"id":"{{{assignHistoryId}}}","createdAt":"{{{assignedAt}}}","addedLabels":[],"fromState":null,"toState":null,"fromAssignee":{"id":"usr-sam","name":"Sam"},"toAssignee":{"id":"{{{toAssigneeId}}}","name":"Joi"}},{"id":"{{{labelHistoryId}}}","createdAt":"{{{labeledAt}}}","addedLabels":[{"id":"lbl-bug","name":"Bug"}],"fromState":null,"toState":null,"fromAssignee":null,"toAssignee":null}]}}
        """;

    private sealed class IntakeRig : IDisposable
    {
        private readonly PollerHarness _poller;

        internal FakeTimeProvider Clock { get; }

        internal SliceHarness Slice { get; } = new();

        internal InMemoryPollCursors Cursors { get; } = new();

        internal ILinearTriageStore Store { get; }

        internal LinearTriageFakes.RecordingGraphStarter Starter { get; } = new();

        internal ConnectionName ConnectionName => _poller.Connection.Name;

        internal OnCallTriageIntake Intake { get; }

        private IntakeRig(
            PollerHarness poller,
            FakeTimeProvider clock,
            InMemoryWorkflowStore workflows,
            InMemoryConnectionStore connections,
            SindriProfile profile,
            ILinearTriageStore store)
        {
            Clock = clock;
            Store = store;
            _poller = poller;
            var escalator = new OnCallEscalator(Slice.Store, Slice.Events, Slice.Ids, new PassThroughScrubber());
            var runtime = new OnCallIntakeRuntime(new FixedProfile(profile), store, workflows, Starter, clock, escalator);
            Intake = new OnCallTriageIntake(connections, [_poller.Poller], Cursors, runtime);
        }

        internal static async Task<IntakeRig> Create(FakeProvider provider, SindriProfile? profile = null, ILinearTriageStore? store = null)
        {
            var clock = new FakeTimeProvider(_now);
            var connections = new InMemoryConnectionStore();
            var poller = PollerHarness.For("linear", provider);
            _ = await connections.Upsert(poller.Connection, CancellationToken.None);
            return new IntakeRig(poller, clock, await LinearTriageFakes.ActiveBugToPr(clock), connections, profile ?? _defaultProfile, store ?? new LinearTriageFakes.MemoryTriageStore());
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

    private sealed class FailOnceDeliveryStore(ILinearTriageStore inner) : ILinearTriageStore
    {
        private bool _failed;

        public ValueTask<Result<LinearTriageStateSnapshot>> Read(CancellationToken cancellationToken) => inner.Read(cancellationToken);

        public ValueTask<Result<Unit>> RecordAction(LinearTriageRecord record, LinearTriageReceipt receipt, CancellationToken cancellationToken) =>
            inner.RecordAction(record, receipt, cancellationToken);

        public ValueTask<Result<Unit>> MarkOnCallBaseline(DateTimeOffset at, CancellationToken cancellationToken) =>
            inner.MarkOnCallBaseline(at, cancellationToken);

        public ValueTask<Result<Unit>> RecordOnCallDelivery(string deliveryKey, CancellationToken cancellationToken)
        {
            if (!_failed)
            {
                _failed = true;
                return ValueTask.FromResult<Result<Unit>>(SindriErrors.LedgerUnavailable.With("simulated store failure"));
            }

            return inner.RecordOnCallDelivery(deliveryKey, cancellationToken);
        }
    }
}
