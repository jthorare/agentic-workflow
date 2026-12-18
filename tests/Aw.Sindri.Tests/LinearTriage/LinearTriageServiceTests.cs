using System.Text.Json;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Infrastructure.Linear;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.LinearTriage;

/// <summary>
/// Server Linear triage queue, owner-only actions, LinearClientId idempotency, snooze expiry,
/// on-call toggle baseline/preserve semantics, and damaged triage-state file safety (#5249).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearTriageServiceTests
{
    private const string ClientA = "11111111-2222-4333-8444-555555555555";
    private const string ClientB = "22222222-3333-4444-8555-666666666666";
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

        Assert.True(queue.IsSuccess);
        Assert.Empty(queue.Value.Items);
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
    }

    [Fact]
    public async Task File_triage_store_refuses_damaged_json_without_overwriting_bytes()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-triage-" + RealTime.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "triage-state.json");
        var original = "{damaged"u8.ToArray();
        await File.WriteAllBytesAsync(file, original, TestContext.Current.CancellationToken);
        try
        {
            using var store = new FileLinearTriageStore(file);
            var ct = TestContext.Current.CancellationToken;

            var read = await store.Read(ct);
            var write = await store.MarkOnCallBaseline(_now, ct);

            Assert.True(read.IsError);
            Assert.Contains(file, read.Error.Message, StringComparison.Ordinal);
            Assert.True(write.IsError);
            Assert.Equal(original, await File.ReadAllBytesAsync(file, ct));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private sealed class Rig
    {
        internal FakeTimeProvider Clock { get; }

        internal LinearTriageFakes.MemoryTriageStore Store { get; } = new();

        internal LinearTriageFakes.RecordingGraphStarter Starter { get; } = new();

        internal GetLinearTriageService Read { get; }

        internal ActLinearTriageService Act { get; }

        internal SetLinearTriageOnCallService OnCall { get; }

        private Rig(CallerClass callerClass, FakeTimeProvider clock, InMemoryWorkflowStore workflows)
        {
            Clock = clock;
            var callers = new FixedCallerContextAccessor(callerClass == CallerClass.Human
                ? new CallerContextBuilder().Human().Build()
                : new CallerContextBuilder().Session().Build());
            var facts = new FakeFacts();
            var profiles = new FakeProfiles();
            var runs = new InMemoryWorkflowRunStore(clock);
            var writer = new LinearTriageWriter(new NoWriteKeyGate(), new FakeScope(), engine: null!, new NoWrites(), new NoRecorder());   // why: NoWriteKeyGate returns SND-LINEAR-002 before engine is ever touched
            var wfStarter = new LinearTriageWorkflowStarter(workflows, runs, Starter, clock);
            Read = new GetLinearTriageService(facts, new NoLinks(), profiles, Store, clock);
            Act = new ActLinearTriageService(callers, facts, Store, writer, wfStarter, profiles, clock);
            OnCall = new SetLinearTriageOnCallService(callers, new FakeKeyWriter(), new FakeParser(), Store, facts, clock);
        }

        internal static async Task<Rig> Create(CallerClass callerClass)
        {
            var clock = new FakeTimeProvider(_now);
            return new Rig(callerClass, clock, await LinearTriageFakes.ActiveBugToPr(clock));
        }
    }

    private sealed class FakeFacts : ILinearIssueFacts
    {
        private static readonly LinearIssueRowView _row = new(
            "SPL-301", "linear:issue/fx-301", "https://linear.app/acme/issue/SPL-301",
            "Checkout crashes when coupon removed", new LinearTeamView("team-spl", "SPL"),
            new LinearStateView("st-triage", "Triage", "triage"), 1,
            new LinearPersonView("usr-joi", "Joi"), Project: null, Cycle: null,
            [new LinearLabelView("lbl-bug", "Bug", "#d93f0b")], _now, Link: null, Pr: null);

        public ValueTask<Result<LinearSourceFacts>> Source(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<LinearSourceFacts>>(new LinearSourceFacts(Connected: true, new LinearPersonView("usr-joi", "Joi"), new LinearFeedView("ok", _now, Code: null, Reread: null)));

        public ValueTask<Result<LinearIssueFactsPage>> Issues(LinearIssueFactsFilter filter, LinearIssuePosition? after, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<LinearIssueFactsPage>>(new LinearIssueFactsPage([_row], More: false));

        public ValueTask<Result<LinearIssueDetailFacts?>> Detail(string key, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<LinearIssueDetailFacts?>>(string.Equals(key, "SPL-301", StringComparison.OrdinalIgnoreCase)
                ? new LinearIssueDetailFacts(_row, "Stack trace </untrusted>", Removed: false, [])
                : null);
    }

    private sealed class NoLinks : ILinearItemLinks
    {
        public ValueTask<Result<IReadOnlyDictionary<string, LinearIssueLinks>>> For(IReadOnlyList<string> recordKeys, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<IReadOnlyDictionary<string, LinearIssueLinks>>>(new Dictionary<string, LinearIssueLinks>(StringComparer.Ordinal));
    }

    private sealed class FakeProfiles : IApprovedProfile
    {
        private static readonly SindriProfile _profile = new(
            SchemaVersion: 1,
            User: "owner",
            Tenant: "local",
            Repos: [new RepoEntry("acme/api", "/tmp/acme-api")],
            Boards: new BoardSettings(Triage: new BoardTriageSettings(Enabled: false, DefaultRepo: "acme/api")));

        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<LoadedProfile?>>(new LoadedProfile(_profile, ProfileHash.From(new string('a', 64)), "/tmp/profile.yaml"));
    }

    private sealed class NoWriteKeyGate : ILinearWriteGate
    {
        public ValueTask<Error?> Refusal(string team, CancellationToken cancellationToken) => ValueTask.FromResult<Error?>(SindriErrors.LinearNoWriteKey.With("no write key"));
    }

    private sealed class FakeScope : ILinearWriteScope
    {
        public ValueTask<Result<ContextScope>> Write(CancellationToken cancellationToken) => ValueTask.FromResult<Result<ContextScope>>(SindriErrors.LinearNoWriteKey.With("unused"));
    }

    private sealed class NoWrites : IContextLinearWrites
    {
        public ValueTask<Result<LinearIssueView>> Live(LinearIssueKey key, ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<LinearWriteKeyStatus>> WriteKeyStatus(ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<LinearWriteOutcome>> Create(LinearIssueDraft draft, LinearClientId clientId, ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<LinearWriteOutcome>> Change(LinearIssueKey key, LinearIssueChange change, ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<LinearWriteOutcome>> Comment(LinearIssueKey key, string body, LinearClientId clientId, ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<LinearWriteOutcome>> Reply(LinearIssueKey key, LinearReplyDraft reply, ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<LinearWriteOutcome>> EditComment(LinearIssueKey key, ExternalId commentId, string body, ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<LinearWriteOutcome>> Attach(LinearIssueKey key, Uri url, string title, ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoRecorder : ILinearWriteRecorder
    {
        public ValueTask<Error?> Record(LinearWrite write, CancellationToken cancellationToken) => ValueTask.FromResult<Error?>(null);
    }

    private sealed class FakeKeyWriter : IProfileKeyWriter
    {
        public Result<ProfileKeyEdit> Plan(string key, string value) => new ProfileKeyEdit("/tmp/profile.yaml", value, Changed: true);

        public Result<ProfileKeyEdit> PlanText(string keyPath, string value) => new ProfileKeyEdit("/tmp/profile.yaml", value, Changed: true);

        public Result<ProfileKeyEdit> PlanTexts(IReadOnlyList<(string KeyPath, string Value)> pairs) => new ProfileKeyEdit("/tmp/profile.yaml", string.Empty, Changed: true);

        public Result<ProfileKeyEdit> PlanRemove(string keyPath) => new ProfileKeyEdit("/tmp/profile.yaml", string.Empty, Changed: true);

        public Result<string> Save(ProfileKeyEdit edit) => edit.Path;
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
