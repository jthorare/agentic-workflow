using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Linear;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.LinearTriage;

/// <summary>
/// Server Linear triage queue, multi-page pagination, owner-only actions, LinearClientId idempotency,
/// partial-write safety, team-id repo resolution, LinearTriageWriter write-through, snooze expiry,
/// and store-before-profile on-call toggle ordering (#5249).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearTriageServiceTests
{
    private const string ClientA = "11111111-2222-4333-8444-555555555555";
    private const string ClientB = "22222222-3333-4444-8555-666666666666";
    private const string ClientC = "33333333-4444-4555-8666-777777777777";
    private static readonly DateTimeOffset _now = new(2026, 12, 18, 2, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Session_caller_is_refused_SND_AUTH_002_on_act_and_on_call_toggle()
    {
        var harness = await Rig.Create(CallerClass.Session);
        var ct = TestContext.Current.CancellationToken;

        var acted = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.Accept, ClientA), ct);
        var toggled = await harness.OnCall.Handle(new SetLinearTriageOnCallRequest(Enabled: true), ct);

        Assert.True(acted.IsError);
        Assert.Equal(SindriErrors.AuthRefused.Code, acted.Error.Code);
        Assert.True(toggled.IsError);
        Assert.Equal(SindriErrors.AuthRefused.Code, toggled.Error.Code);
        Assert.Empty(harness.Starter.Started);
    }

    [Fact]
    public async Task Accept_and_start_triggers_bug_to_pr_once_with_fenced_payload_and_same_client_id_replays()
    {
        var harness = await Rig.Create(CallerClass.Human);
        var ct = TestContext.Current.CancellationToken;

        var first = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.AcceptAndStart, ClientA), ct);
        var replay = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.AcceptAndStart, ClientA), ct);
        var queue = await harness.Read.Handle(new GetLinearTriageRequest(), ct);

        Assert.True(first.IsSuccess);
        Assert.Equal("applied", first.Value.Outcome);
        Assert.Equal("bug-to-pr@1:1", first.Value.RunId);
        Assert.Equal("started", first.Value.WorkflowStatus);
        Assert.True(replay.IsSuccess);
        Assert.Equal("replayed", replay.Value.Outcome);
        Assert.Equal(first.Value.RunId, replay.Value.RunId);
        var started = Assert.Single(harness.Starter.Started);
        Assert.Equal("bug-to-pr", started.Slug.Value);

        using var trigger = JsonDocument.Parse(started.Trigger);
        var payload = trigger.RootElement.GetProperty("payload");
        Assert.False(payload.GetProperty("autoClose").GetBoolean());
        Assert.False(payload.GetProperty("autoMerge").GetBoolean());
        Assert.StartsWith("<untrusted source=\"linear:issue\">", payload.GetProperty("title").GetString(), StringComparison.Ordinal);
        Assert.Contains("&lt;/untrusted&gt;", payload.GetProperty("description").GetString(), StringComparison.Ordinal);
        Assert.True(queue.IsSuccess);
        Assert.Empty(queue.Value.Items);
    }

    [Fact]
    public async Task Accept_and_start_partial_write_failure_does_not_launch_second_workflow_on_retry()
    {
        var harness = await Rig.Create(CallerClass.Human);
        harness.Store.FailRecordActionOnCall = 2;
        harness.Store.ScheduledWriteError = SindriErrors.LedgerUnavailable.With("disk full");
        var ct = TestContext.Current.CancellationToken;

        var first = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.AcceptAndStart, ClientA), ct);
        var retrySameClient = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.AcceptAndStart, ClientA), ct);
        var retryOtherClient = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.AcceptAndStart, ClientB), ct);

        Assert.True(first.IsError);
        Assert.Equal(SindriErrors.LedgerUnavailable.Code, first.Error.Code);
        Assert.True(retrySameClient.IsSuccess);
        Assert.Equal("replayed", retrySameClient.Value.Outcome);
        Assert.True(retryOtherClient.IsSuccess);
        Assert.Equal("replayed", retryOtherClient.Value.Outcome);
        _ = Assert.Single(harness.Starter.Started);
    }

    [Fact]
    public async Task Accept_and_start_resolves_repo_by_team_id_before_team_key_and_default()
    {
        var profile = new SindriProfile(
            SchemaVersion: 1,
            User: "owner",
            Tenant: "local",
            Repos: [new RepoEntry("acme/payments", "/tmp/acme-payments"), new RepoEntry("acme/api", "/tmp/acme-api")],
            Boards: new BoardSettings(Triage: new BoardTriageSettings(
                Enabled: false,
                DefaultRepo: "acme/api",
                TeamRepos: new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["team-spl"] = "acme/payments",
                    ["SPL"] = "acme/api",
                })));
        var harness = await Rig.Create(CallerClass.Human, profile: profile);
        var ct = TestContext.Current.CancellationToken;

        var acted = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.AcceptAndStart, ClientA), ct);

        Assert.True(acted.IsSuccess);
        var started = Assert.Single(harness.Starter.Started);
        using var trigger = JsonDocument.Parse(started.Trigger);
        Assert.Equal("acme/payments", trigger.RootElement.GetProperty("payload").GetProperty("repo").GetString());
    }

    [Fact]
    public async Task Snooze_hides_issue_until_expiry_and_resurfaces_afterwards()
    {
        var harness = await Rig.Create(CallerClass.Human);
        var ct = TestContext.Current.CancellationToken;

        var snoozed = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.Snooze, ClientB, SnoozeHours: 4), ct);
        var during = await harness.Read.Handle(new GetLinearTriageRequest(), ct);
        harness.Clock.Advance(TimeSpan.FromHours(5));
        var after = await harness.Read.Handle(new GetLinearTriageRequest(), ct);

        Assert.True(snoozed.IsSuccess);
        Assert.Empty(during.Value.Items);
        Assert.Equal(1, during.Value.SnoozedCount);
        Assert.Equal("SPL-301", Assert.Single(after.Value.Items).Key);
        Assert.Equal(0, after.Value.SnoozedCount);
    }

    [Fact]
    public async Task Get_triage_paginates_past_suppressed_first_page_to_surface_older_active_issues()
    {
        var newest = Rig.Row("SPL-401", "linear:issue/fx-401", _now);
        var second = Rig.Row("SPL-402", "linear:issue/fx-402", _now.AddMinutes(-1));
        var olderOne = Rig.Row("SPL-403", "linear:issue/fx-403", _now.AddMinutes(-2));
        var olderTwo = Rig.Row("SPL-404", "linear:issue/fx-404", _now.AddMinutes(-3));
        var facts = Rig.DefaultFacts()
            .WithPageSize(2)
            .WithIssues(newest, second, olderOne, olderTwo)
            .WithDetails(
                new LinearIssueDetailFacts(newest, string.Empty, Removed: false, []),
                new LinearIssueDetailFacts(second, string.Empty, Removed: false, []));
        var harness = await Rig.Create(CallerClass.Human, facts: facts);
        var ct = TestContext.Current.CancellationToken;

        _ = await harness.Act.Handle(new ActLinearTriageRequest("SPL-401", LinearTriageActionKind.Decline, ClientA), ct);
        _ = await harness.Act.Handle(new ActLinearTriageRequest("SPL-402", LinearTriageActionKind.Snooze, ClientB, SnoozeHours: 4), ct);

        var queue = await harness.Read.Handle(new GetLinearTriageRequest(), ct);

        Assert.True(queue.IsSuccess);
        Assert.Equal(["SPL-403", "SPL-404"], queue.Value.Items.Select(static i => i.Key), StringComparer.Ordinal);
        Assert.Equal(1, queue.Value.SnoozedCount);
        Assert.Equal(2, facts.Asked.Count);
    }

    [Fact]
    public async Task On_call_toggle_baselines_on_first_enable_and_preserves_history_when_disabled()
    {
        var harness = await Rig.Create(CallerClass.Human);
        var ct = TestContext.Current.CancellationToken;
        _ = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.Decline, ClientA), ct);

        var on = await harness.OnCall.Handle(new SetLinearTriageOnCallRequest(Enabled: true), ct);
        var off = await harness.OnCall.Handle(new SetLinearTriageOnCallRequest(Enabled: false), ct);
        var snapshot = await harness.Store.Read(ct);

        Assert.True(on.IsSuccess);
        Assert.True(on.Value.OnCall.Enabled);
        Assert.True(on.Value.Baselined);
        Assert.True(off.IsSuccess);
        Assert.False(off.Value.OnCall.Enabled);
        _ = Assert.NotNull(snapshot.Value.OnCallBaselineAt);
        Assert.True(snapshot.Value.Decisions.ContainsKey("SPL-301"));
        Assert.Equal(2, harness.KeyWriter.SaveCalls);
    }

    [Fact]
    public async Task On_call_toggle_fails_without_saving_profile_when_store_is_damaged_or_unwritable()
    {
        var harness = await Rig.Create(CallerClass.Human);
        var ct = TestContext.Current.CancellationToken;
        harness.Store.ReadError = SindriErrors.LedgerUnavailable.With("triage-state.json damaged");

        var onReadFail = await harness.OnCall.Handle(new SetLinearTriageOnCallRequest(Enabled: true), ct);
        Assert.True(onReadFail.IsError);
        Assert.Equal(SindriErrors.LedgerUnavailable.Code, onReadFail.Error.Code);
        Assert.Equal(0, harness.KeyWriter.SaveCalls);

        harness.Store.ReadError = null;
        harness.Store.WriteError = SindriErrors.LedgerUnavailable.With("triage-state.json read-only");

        var onWriteFail = await harness.OnCall.Handle(new SetLinearTriageOnCallRequest(Enabled: true), ct);
        Assert.True(onWriteFail.IsError);
        Assert.Equal(SindriErrors.LedgerUnavailable.Code, onWriteFail.Error.Code);
        Assert.Equal(0, harness.KeyWriter.SaveCalls);
    }

    [Fact]
    public async Task Linear_triage_writer_pushes_state_change_and_records_write_when_gate_is_enabled()
    {
        var lookups = new LinearTeamLookups(
            ExternalId.From("team-spl"),
            "SPL",
            [
                new LinearLookupState(ExternalId.From("st-triage"), "Triage", "triage", 0),
                new LinearLookupState(ExternalId.From("st-todo"), "Todo", "unstarted", 1),
                new LinearLookupState(ExternalId.From("st-canceled"), "Canceled", "canceled", 2),
            ],
            [],
            [],
            [],
            "Payments",
            _now);
        var engine = FakeContextEngine.WithLookups((_, _) => Results.Success<LinearTeamLookups?>(lookups));
        var harness = await Rig.Create(CallerClass.Human, writeGate: new FakeLinearWriteGate(), engine: engine);
        var ct = TestContext.Current.CancellationToken;

        var accepted = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.Accept, ClientA), ct);
        var declined = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.Decline, ClientC), ct);

        Assert.True(accepted.IsSuccess);
        Assert.True(accepted.Value.SyncedToLinear);
        Assert.True(declined.IsSuccess);
        Assert.True(declined.Value.SyncedToLinear);
        Assert.Equal(2, harness.Writes.Calls.Count);
        Assert.Equal(ExternalId.From("st-todo"), harness.Writes.Calls[0].Change!.StateId.Value);   // why: LinearTriageWriter always passes a Change with StateId set
        Assert.Equal(ExternalId.From("st-canceled"), harness.Writes.Calls[1].Change!.StateId.Value);   // why: LinearTriageWriter always passes a Change with StateId set
        Assert.Equal(2, harness.Recorder.Recorded.Count);
        var recorded = harness.Recorder.Recorded[0];
        Assert.Equal((EventTypes.LinearIssueChanged, "SPL", "SPL-301", "state"), (recorded.Type, recorded.Team, recorded.Issue, recorded.Fields));
        Assert.Null(recorded.ClientId);
    }

    // why: Linear took the state change, so failing the action would have the owner send it again (#5485)
    [Fact]
    public async Task A_triage_state_change_linear_took_is_synced_when_only_its_event_record_fails()
    {
        var lookups = new LinearTeamLookups(ExternalId.From("team-spl"), "SPL", [new LinearLookupState(ExternalId.From("st-todo"), "Todo", "unstarted", 1)], [], [], [], "Payments", _now);
        var harness = await Rig.Create(CallerClass.Human, writeGate: new FakeLinearWriteGate(), engine: FakeContextEngine.WithLookups((_, _) => Results.Success<LinearTeamLookups?>(lookups)));
        harness.Recorder.Failing = SindriErrors.NotRunning.With("the control plane doesn't hold the lease");

        var accepted = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.Accept, ClientA), TestContext.Current.CancellationToken);

        Assert.True(accepted.IsSuccess, accepted.IsError ? accepted.Error.ToString() : null);
        Assert.True(accepted.Value.SyncedToLinear);
        _ = Assert.Single(harness.Writes.Calls);
        Assert.False(Assert.Single(harness.Recorder.Cancellable));
    }

    [Fact]
    public async Task Send_to_board_adds_card_to_triage_board_replays_client_id_and_hides_issue_from_queue()
    {
        var harness = await Rig.Create(CallerClass.Human);
        var ct = TestContext.Current.CancellationToken;

        var first = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.SendToBoard, ClientA), ct);
        var replay = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.SendToBoard, ClientA), ct);
        var queue = await harness.Read.Handle(new GetLinearTriageRequest(), ct);

        Assert.True(first.IsSuccess);
        Assert.Equal("applied", first.Value.Outcome);
        Assert.Equal(LinearTriageActionKind.SendToBoard, first.Value.Action);
        Assert.Equal("Added SPL-301 to Triage board (To Do)", first.Value.Message);
        Assert.Null(first.Value.RunId);
        Assert.True(replay.IsSuccess);
        Assert.Equal("replayed", replay.Value.Outcome);
        Assert.Equal(first.Value.Message, replay.Value.Message);
        var added = Assert.Single(harness.BoardIntake.Added);
        Assert.Equal(("SPL-301", "linear:issue/fx-301", "acme/api"), (added.Key, added.Record, added.Repo));
        Assert.True(queue.IsSuccess);
        Assert.Empty(queue.Value.Items);
    }

    [Fact]
    public async Task Send_to_board_reports_dispatched_workflow_run_and_pushes_linear_accept_when_write_enabled()
    {
        var lookups = new LinearTeamLookups(
            ExternalId.From("team-spl"),
            "SPL",
            [new LinearLookupState(ExternalId.From("st-todo"), "Todo", "unstarted", 1)],
            [],
            [],
            [],
            "Payments",
            _now);
        var engine = FakeContextEngine.WithLookups((_, _) => Results.Success<LinearTeamLookups?>(lookups));
        var harness = await Rig.Create(CallerClass.Human, writeGate: new FakeLinearWriteGate(), engine: engine);
        harness.BoardIntake.NextRun = WorkflowRunId.From("bug-fix@1:1");
        var ct = TestContext.Current.CancellationToken;

        var sent = await harness.Act.Handle(new ActLinearTriageRequest("SPL-301", LinearTriageActionKind.SendToBoard, ClientA), ct);

        Assert.True(sent.IsSuccess);
        Assert.True(sent.Value.SyncedToLinear);
        Assert.Equal("bug-fix@1:1", sent.Value.RunId);
        Assert.Equal("started", sent.Value.WorkflowStatus);
        Assert.Equal("Added SPL-301 to Triage board (To Do) · started bug-fix@1:1", sent.Value.Message);
        _ = Assert.Single(harness.Writes.Calls);
    }

    private sealed class Rig
    {
        private static readonly SindriProfile _defaultProfile = new(
            SchemaVersion: 1,
            User: "owner",
            Tenant: "local",
            Repos: [new RepoEntry("acme/api", "/tmp/acme-api")],
            Boards: new BoardSettings(Triage: new BoardTriageSettings(Enabled: false, DefaultRepo: "acme/api")));

        internal FakeTimeProvider Clock { get; }

        internal FakeLinearTriageStore Store { get; } = new();

        internal LinearTriageFakes.RecordingGraphStarter Starter { get; } = new();

        internal RecordingTriageBoardIntake BoardIntake { get; } = new();

        internal FakeContextLinearWrites Writes { get; } = new();

        internal FakeLinearWriteRecorder Recorder { get; } = new();

        internal FakeKeyWriter KeyWriter { get; } = new();

        internal GetLinearTriageService Read { get; }

        internal ActLinearTriageService Act { get; }

        internal SetLinearTriageOnCallService OnCall { get; }

        private Rig(
            CallerClass callerClass,
            FakeTimeProvider clock,
            InMemoryWorkflowStore workflows,
            FakeLinearIssueFacts facts,
            SindriProfile profile,
            FakeLinearWriteGate gate,
            FakeContextEngine engine)
        {
            Clock = clock;
            var callers = new FixedCallerContextAccessor(callerClass == CallerClass.Human
                ? new CallerContextBuilder().Human().Build()
                : new CallerContextBuilder().Session().Build());
            var profiles = new FakeProfiles(profile);
            var runs = new InMemoryWorkflowRunStore(clock);
            var writer = new LinearTriageWriter(gate, new FakeLinearWriteScope(), engine, Writes, Recorder);
            var wfStarter = new LinearTriageWorkflowStarter(workflows, runs, Starter, clock);
            var dispatcher = new LinearTriageDispatcher(wfStarter, profiles, BoardIntake);
            Read = new GetLinearTriageService(facts, new FakeLinearItemLinks(), profiles, Store, clock);
            Act = new ActLinearTriageService(callers, facts, Store, writer, dispatcher, clock);
            OnCall = new SetLinearTriageOnCallService(callers, KeyWriter, new FakeParser(), Store, facts, clock);
        }

        internal static async Task<Rig> Create(
            CallerClass callerClass,
            FakeLinearIssueFacts? facts = null,
            SindriProfile? profile = null,
            FakeLinearWriteGate? writeGate = null,
            FakeContextEngine? engine = null)
        {
            var clock = new FakeTimeProvider(_now);
            return new Rig(
                callerClass,
                clock,
                await LinearTriageFakes.ActiveBugToPr(clock),
                facts ?? DefaultFacts(),
                profile ?? _defaultProfile,
                writeGate ?? new FakeLinearWriteGate().Off(SindriErrors.LinearNoWriteKey.Code),
                engine ?? FakeContextEngine.Instance);
        }

        internal static LinearIssueRowView Row(string key, string record, DateTimeOffset updatedAt) => new(
            key,
            record,
            "https://linear.app/acme/issue/" + key,
            "Checkout crashes when coupon removed",
            new LinearTeamView("team-spl", "SPL"),
            new LinearStateView("st-triage", "Triage", "triage"),
            1,
            new LinearPersonView("usr-joi", "Joi"),
            Project: null,
            Cycle: null,
            [new LinearLabelView("lbl-bug", "Bug", "#d93f0b")],
            updatedAt,
            Link: null,
            Pr: null);

        internal static FakeLinearIssueFacts DefaultFacts()
        {
            var row = Row("SPL-301", "linear:issue/fx-301", _now);
            return new FakeLinearIssueFacts()
                .WithSource(new LinearSourceFacts(Connected: true, new LinearPersonView("usr-joi", "Joi"), new LinearFeedView("ok", _now, Code: null, Reread: null)))
                .WithIssues(row)
                .WithDetails(new LinearIssueDetailFacts(row, "Stack trace </untrusted>", Removed: false, []));
        }
    }

    private sealed class RecordingTriageBoardIntake : ITriageBoardIntake
    {
        internal List<TriageBoardIssue> Added { get; } = [];

        internal WorkflowRunId? NextRun { get; set; }

        public ValueTask<Result<TriageBoardCardAdded>> AddIssue(TriageBoardIssue issue, CancellationToken cancellationToken)
        {
            Added.Add(issue);
            return ValueTask.FromResult<Result<TriageBoardCardAdded>>(new TriageBoardCardAdded(
                BoardId.From("brd_triage"),
                "Triage",
                BoardCardId.From("crd_00000000000000000000000000000001"),
                "To Do",
                NextRun));
        }
    }

    private sealed class FakeProfiles(SindriProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<LoadedProfile?>>(new LoadedProfile(profile, ProfileHash.From(new string('a', 64)), "/tmp/profile.yaml"));
    }

    private sealed class FakeKeyWriter : IProfileKeyWriter
    {
        internal int SaveCalls { get; private set; }

        public Result<ProfileKeyEdit> Plan(string key, string value) => new ProfileKeyEdit("/tmp/profile.yaml", value, Changed: true);

        public Result<ProfileKeyEdit> PlanText(string keyPath, string value) => new ProfileKeyEdit("/tmp/profile.yaml", value, Changed: true);

        public Result<ProfileKeyEdit> PlanTexts(IReadOnlyList<(string KeyPath, string Value)> pairs) => new ProfileKeyEdit("/tmp/profile.yaml", string.Empty, Changed: true);

        public Result<ProfileKeyEdit> PlanRemove(string keyPath) => new ProfileKeyEdit("/tmp/profile.yaml", string.Empty, Changed: true);

        public Result<string> Save(ProfileKeyEdit edit)
        {
            SaveCalls++;
            return edit.Path;
        }
    }

    private sealed class FakeParser : IProfileTextParser
    {
        public Result<LoadedProfile> Parse(string text, string path)
        {
            var enabled = string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);
            var profile = new SindriProfile(SchemaVersion: 1, User: "owner", Tenant: "local", Repos: [new RepoEntry("acme/api", "/tmp/acme-api")], Boards: new BoardSettings(Triage: new BoardTriageSettings(Enabled: enabled, DefaultRepo: "acme/api")));
            return new LoadedProfile(profile, ProfileHash.From(new string('b', 64)), path);
        }

        public Result<LoadedProfile> Recheck(SindriProfile profile, string path) => new LoadedProfile(profile, ProfileHash.From(new string('b', 64)), path);
    }
}
