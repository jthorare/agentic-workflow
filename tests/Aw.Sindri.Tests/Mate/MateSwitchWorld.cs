using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Usage;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Mate;
using Aw.Sindri.Tests.StartSession;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>A Mate with three agents that can take over from each other (issue 5696), on stub agents: a fake tmux, fake transcripts and the real start of the Mate.</summary>
internal sealed class MateSwitchWorld : IDisposable
{
    public const string ClaudeTalk = "0a1b2c3d-0000-4000-8000-00000000000a";
    public const string GeminiTalk = "0a1b2c3d-0000-4000-8000-00000000000b";
    private const string Uuid = "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$";

    private readonly string _home = Directory.CreateTempSubdirectory("aw-mate-switch-").FullName;
    private readonly MateLaunchRegistry _launch;

    public MateSwitchWorld()
    {
        _launch = new MateLaunchRegistry(new LauncherOptions(_home));
        Host = new FakeSessionHost { AnswersPresence = true };
        Profile();
    }

    public FakeTimeProvider Clock { get; } = new(KnownInstants.Epoch);

    public FakeSessionHost Host { get; }

    public InMemoryMateRecordStore Records { get; } = new();

    public InMemorySessionSnapshot Snapshot { get; } = new();

    public FakeMateTranscript Transcript { get; } = new();

    public InMemoryMateReceiptStore Receipts { get; } = new();

    public FakeMateLimits Limits { get; } = new();

    public FakeStartChecks Checks { get; } = new();

    public InMemoryProfiles Profiles { get; } = new();

    public List<IUsageLimitReader> Usage { get; } = [];

    public HashSet<string> CannotStart { get; } = new(StringComparer.Ordinal);

    public FakeModelCatalog Models { get; } = new FakeModelCatalog()
        .With(AgentId.From("antigravity"), Model("gemini-4-orchestrator-neon-high"), Model("gemini-3.5-neon-high"), Model("gemini-4-neon-low"), Model("gemini-4-neon-high"), Model("claude-opus-5"))
        .With(AgentId.From("claude-code"), Model("sonnet"), Model("opus"));

    public MateRecord Record => Records.Record ?? throw new InvalidOperationException("no record");

    public string Handoff => File.ReadAllText(Path.Combine(_home, "mate", "handoff.md"));

    public IReadOnlyList<string> LastArgv => Host.Started[^1].Argv;

    public MateStarts Starts { get; } = new();

    public void Dispose() => Directory.Delete(_home, recursive: true);

    public void Profile(string? switchOnLimit = null, string? target = null, IReadOnlyDictionary<string, string>? pin = null) => Profiles.Live = new LoadedProfile(
        new SindriProfile(1, "owner", Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: target is null ? null : AgentId.From(target), Pin: pin, SwitchOnLimit: switchOnLimit))),
        ProfileHash.From(new string('a', 64)),
        "/tmp/profile.yaml");

    /// <summary>A Mate that runs on <paramref name="agent"/> with a conversation Sindri knows.</summary>
    public async Task Runs(string agent = "claude-code", string talk = ClaudeTalk)
    {
        _ = await Host.Start(new HostSession("snd-mate", Path.Combine(_home, "mate"), [agent], new Dictionary<string, string>(StringComparer.Ordinal)), TimeSpan.FromSeconds(1), CancellationToken.None);
        Records.Record = new MateRecord(Wanted: true, AgentId.From(agent), SessionId.From(talk)) { ForwarderPort = 4242, Launch = A.FirstLaunchId };
    }

    public void Says(SessionState state, string agent = "claude-code", string talk = ClaudeTalk) => Snapshot.Publish(new SessionSnapshot(
        [new ObservedSession(new SessionRef(AgentId.From(agent), SessionId.From(talk)), 1, 1, state, StateSource.Record, DateTimeOffset.UnixEpoch) { IdKnown = true, Cwd = Path.Combine(_home, "mate") }],
        [], [], Clock.GetUtcNow()));

    public static MateLine You(int minute, string text) => new(minute, Yours: true, KnownInstants.Epoch.AddMinutes(minute), text);

    public static MateLine Mate(int minute, string text) => new(minute, Yours: false, KnownInstants.Epoch.AddMinutes(minute), text);

    public MateKeeper Keeper() => new(Runner(), Seat(), Records, Sight(), Switcher());

    public GetMateService Get(CallerContext? caller = null) => new(Seat(), new FakeMateForwarder(4242), new FixedCallerContextAccessor(caller ?? A.Caller().Human().Build()), Records);

    public SwitchMateService Switch(CallerContext? caller = null) => new(
        Switcher(), Agents(), Runner(), Sight(), new FixedCallerContextAccessor(caller ?? A.Caller().Human().Build()),
        new RestartMateRun(new MateSessionTests.NeverStops(), TimeProvider.System, NullLogger<RestartMateRun>.Instance));

    public RestartMateService Restart(CallerContext? caller = null) => new(
        Runner(), Seat(), new FakeMateForwarder(4242), new FixedCallerContextAccessor(caller ?? A.Caller().Human().Build()),
        new RestartMateRun(new MateSessionTests.NeverStops(), TimeProvider.System, NullLogger<RestartMateRun>.Instance));

    private MateSight Sight() => new(Snapshot, new FakeSindriHome(_home), Starts);

    private MateSwitcher Switcher() => new(Runner(), Agents(), new MateHandoff(Transcript, Receipts), Limits, Records, Starts);

    private MateSeat Seat() => new(Host, Host);

    private MateUsage UsageLeft() => new(Usage, Clock);

    private MateAgents Agents() => new(Catalog(), Checks, Models, Profiles, UsageLeft(), Clock);

    private MateRunner Runner() => new(Seat(), new FakeMateForwarder(4242), new Starter(this), Records, Starts, Agents()) { Settle = TimeSpan.Zero };

    private static ModelFacts Model(string slug) => new(slug, slug, ModelSource.Discovered);

    private static FixedAgentCatalog Catalog() => new(
        Entry("claude-code", "claude", ModelForm.ClaudeFlag, ["{bin}", "--resume", "{sessionId}"], PolicyForm.ClaudeSettingsFile) with { Open = ["{bin}", "--session-id", "{sessionId}"], SessionIdMode = SessionIdMode.PreChosenUuid },
        Entry("codex", "codex", ModelForm.CodexFlag, ["{bin}", "resume", "{sessionId}"], PolicyForm.CodexOverrides),
        Entry("antigravity", "agy", ModelForm.Antigravity, ["{bin}", "--conversation", "{sessionId}"], PolicyForm.Antigravity));

    private static AgentEntry Entry(string id, string bin, ModelForm model, string[] resume, PolicyForm policy) =>
        new(AgentId.From(id), Label: id, Bin: bin, ProcessName: bin, Transcripts: null, Resume: resume) { ModelForm = model, PolicyForm = policy, SessionIdMode = SessionIdMode.Reported, SessionIdPattern = Uuid };

    // the Mate's own start, except for the agents a test says can't start
    private sealed class Starter(MateSwitchWorld world) : IMateStarter
    {
        public async ValueTask<Result<MateRecord>> Start(int forwarderPort, MateRecord? resume, MateChoice? choice, CancellationToken cancellationToken) =>
            choice is not null && world.CannotStart.Contains(choice.Agent.Value)
                ? SindriErrors.MateStartFailed.With("tmux refused")
                : await new MateStarter(new MateFolder(new FakeSindriHome(world._home)), world._launch, Catalog(), new Testing.Connections.FakeEnvironment(), world.Host, rexHost: null, new MateOwnerChoices(world.Profiles, standing: null))
                    .Start(forwarderPort, resume, choice, cancellationToken);
    }
}
