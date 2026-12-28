using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Features.CheckSandbox;
using Aw.Sindri.Testing.Sandbox;
using Aw.Sindri.Tests.Sandbox;

namespace Aw.Sindri.Tests.CheckSandbox;

/// <summary>Doctor's sandbox rows say what the Check again card says (sandbox spec §8): one sentence per (code, reason), the command as the fix.</summary>
[Lane(TestLane.Unit)]
public sealed class SandboxDoctorChecksTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SandboxBlocker Blocker(ErrorDefinitionPair pair, ModelLoginSource? source = null) =>
        SandboxBlocker.Of(SandboxRefusal.For(pair.Error, pair.Reason, source: source));

    private const long Gib = 1024L * 1024 * 1024;

    private static Task<IReadOnlyList<DoctorCheck>> Run(ISandboxChecks checks, ISandbox? sandbox = null, SandboxSettings? settings = null, long ramGib = 62, params string[] repos) =>
        new SandboxDoctorChecks(checks, sandbox ?? new PassThroughSandbox(), TimeProvider.System, new Approved(settings, repos), new Machine(ramGib * Gib)).Run(Token).AsTask();

    /// <summary>The rows the checks' blockers or ready line make: not the limits, hooks and inner rows.</summary>
    private static bool IsProbeRow(DoctorCheck row) => string.Equals(row.Name, "sandbox", StringComparison.Ordinal) || string.Equals(row.Name, "sandbox:login", StringComparison.Ordinal);

    private static string Golden(string id) =>
        (string)SandboxGoldens.Object("doctor.json")["lines"]!.AsArray().Single(l => (string)l!["id"]! == id)!["text"]!;

    private static DoctorCheck Row(IReadOnlyList<DoctorCheck> rows, string name) => rows.Single(r => string.Equals(r.Name, name, StringComparison.Ordinal));

    [Fact]
    public async Task A_ready_box_says_so_with_the_mechanism_and_the_checks_passed()
    {
        var rows = await Run(new Report());

        var row = Assert.Single(rows, IsProbeRow);
        Assert.Equal(("sandbox", CheckState.Ok), (row.Name, row.State));
        Assert.StartsWith("sandbox ready: test-only pass-through, 4 checks passed in ", row.Detail, StringComparison.Ordinal);
        Assert.EndsWith(" ms", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_blocker_is_its_golden_sentence_with_the_command_as_the_fix()
    {
        var rows = await Run(new Report(Blocker(new(SindriErrors.LaunchSandboxUnavailable, SandboxReasons.NoUserManager))));

        var row = Assert.Single(rows, IsProbeRow);
        Assert.Equal(("sandbox", CheckState.Fail), (row.Name, row.State));
        Assert.Equal("The sandbox needs your user session manager, which isn't running. Run `loginctl enable-linger $USER`, then press Check again.", row.Detail);
        Assert.Equal("loginctl enable-linger $USER", row.Fix);
    }

    [Fact]
    public async Task A_login_blocker_is_the_login_row_and_picks_its_sentence_by_source()
    {
        var rows = await Run(new Report(Blocker(new(SindriErrors.LaunchLoginUnavailable, SandboxReasons.NoLogin), ModelLoginSource.OwnerCopy)));

        var row = Assert.Single(rows, IsProbeRow);
        Assert.Equal(("sandbox:login", CheckState.Fail), (row.Name, row.State));
        Assert.Equal("Claude Code (or Codex) isn't signed in for Steps. Sign in as yourself, then press Check again.", row.Detail);
    }

    [Fact]
    public async Task Unsupported_platform_is_gray_information_never_a_fault()
    {
        var rows = await Run(new Report(Blocker(new(SindriErrors.LaunchSandboxUnavailable, SandboxReasons.UnsupportedPlatform))));

        var row = Assert.Single(rows, IsProbeRow);
        Assert.Equal(CheckState.Ok, row.State);
        Assert.Null(row.Fix);
        Assert.Equal("Steps can't run by themselves on this operating system: Sindri has a sandbox for Linux and macOS only.", row.Detail);
    }

    [Fact]
    public async Task Every_blocker_gets_its_own_row()
    {
        var rows = await Run(new Report(
            Blocker(new(SindriErrors.LaunchSandboxUnavailable, SandboxReasons.NoForwarder)),
            Blocker(new(SindriErrors.LaunchUnconfinable, SandboxReasons.FormNone))));

        Assert.Equal(2, rows.Count(IsProbeRow));
    }

    [Fact]
    public async Task Limits_say_one_agents_memory_against_the_machine_and_count_no_sessions()
    {
        var rows = await Run(new Report(), settings: new SandboxSettings(Limits: new SandboxLimits(Memory: "12GiB", Sessions: 100)));

        var row = Row(rows, "sandbox:limits");
        Assert.Equal(CheckState.Ok, row.State);
        Assert.Equal(Golden("limits").Replace("limits: ", string.Empty, StringComparison.Ordinal), row.Detail);
    }

    [Fact]
    public async Task Limits_warn_when_one_agents_memory_is_more_than_the_machine_has()
    {
        var rows = await Run(new Report(), settings: new SandboxSettings(Limits: new SandboxLimits(Memory: "32GiB")), ramGib: 16);

        var row = Row(rows, "sandbox:limits");
        Assert.Equal(CheckState.Warn, row.State);
        Assert.Equal(Golden("limits-over").Replace("limits: ", string.Empty, StringComparison.Ordinal), row.Detail);
    }

    [Fact]
    public async Task Hooks_say_not_checked_yet_because_nothing_records_the_canary_result()
    {
        var row = Row(await Run(new Report()), "sandbox:hooks");

        Assert.Equal(CheckState.Ok, row.State);
        Assert.Equal(Golden("hooks-unchecked").Replace("hooks: ", string.Empty, StringComparison.Ordinal), row.Detail);
    }

    [Fact]
    public async Task The_agents_own_sandboxes_are_off_unless_the_profile_turns_them_on()
    {
        var off = Row(await Run(new Report()), "sandbox:inner");
        var on = Row(await Run(new Report(), settings: new SandboxSettings(Inner: InnerSandbox.On)), "sandbox:inner");

        Assert.Equal(CheckState.Ok, off.State);
        Assert.Equal(Golden("inner").Replace("agents' own sandboxes: ", string.Empty, StringComparison.Ordinal), off.Detail);
        Assert.Equal("on", on.Detail);
    }

    [Fact]
    public async Task A_ready_box_says_sessions_the_human_opens_are_sandboxed_too()
    {
        var row = Row(await Run(new Report()), "sandbox:attended");

        Assert.Equal(CheckState.Ok, row.State);
        Assert.Null(row.Fix);
        Assert.Equal(Golden("attended").Replace("sessions you open: ", string.Empty, StringComparison.Ordinal), row.Detail);
    }

    [Fact]
    public async Task A_blocked_box_has_no_attended_row_because_nothing_is_sandboxed_there()
    {
        var rows = await Run(new Report(Blocker(new(SindriErrors.LaunchSandboxUnavailable, SandboxReasons.NoUserManager))));

        Assert.DoesNotContain(rows, r => string.Equals(r.Name, "sandbox:attended", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Global_sandbox_mode_off_warns_without_running_blockers_or_attended_row()
    {
        var rows = await Run(
            new Report(Blocker(new(SindriErrors.LaunchSandboxUnavailable, SandboxReasons.NoUserManager))),
            settings: new SandboxSettings(Mode: SandboxMode.Off));

        var row = Assert.Single(rows, IsProbeRow);
        Assert.Equal(("sandbox", CheckState.Warn), (row.Name, row.State));
        Assert.Contains("sandbox.mode: off", row.Detail, StringComparison.Ordinal);
        Assert.Null(row.Fix);
        Assert.DoesNotContain(rows, r => string.Equals(r.Name, "sandbox:attended", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Per_repo_sandbox_mode_off_keeps_probe_and_warns_on_mode_row()
    {
        var settings = new SandboxSettings(Repos: new Dictionary<string, SandboxRepoSettings>(StringComparer.Ordinal)
        {
            ["web"] = new(Mode: SandboxMode.Off),
            ["api"] = new(Mode: SandboxMode.Enforce),
        });

        var rows = await Run(new Report(), settings: settings);

        Assert.Equal(CheckState.Ok, Row(rows, "sandbox").State);
        var mode = Row(rows, "sandbox:mode");
        Assert.Equal(CheckState.Warn, mode.State);
        Assert.Contains("web", mode.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("api", mode.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Global_sandbox_mode_off_with_enforced_repo_override_runs_probe_and_reports_override()
    {
        var settings = new SandboxSettings(
            Mode: SandboxMode.Off,
            Repos: new Dictionary<string, SandboxRepoSettings>(StringComparer.Ordinal) { ["secure"] = new(Mode: SandboxMode.Enforce) });

        var rows = await Run(new Report(), settings: settings);

        Assert.Equal(CheckState.Ok, Row(rows, "sandbox").State);
        var mode = Row(rows, "sandbox:mode");
        Assert.Equal(CheckState.Warn, mode.State);
        Assert.Contains("sandbox.mode: off", mode.Detail, StringComparison.Ordinal);
        Assert.Contains("secure", mode.Detail, StringComparison.Ordinal);
    }

    private static SandboxSettings OffFor(params string[] repos) =>
        new(Repos: repos.ToDictionary(static r => r, static _ => new SandboxRepoSettings(Mode: SandboxMode.Off), StringComparer.Ordinal));

    [Fact]
    public async Task The_checks_are_not_run_when_the_sandbox_is_off_for_every_repo()
    {
        var checks = new Report();

        var rows = await Run(checks, settings: OffFor("web", "api"), repos: ["web", "api"]);

        Assert.Equal(0, checks.Runs);
        var row = Assert.Single(rows, IsProbeRow);
        Assert.Equal((CheckState.Ok, "sandbox checks not run: off for every repo of the profile (Code steps still use test-only pass-through)"), (row.State, row.Detail));
        Assert.Equal(CheckState.Warn, Row(rows, "sandbox:mode").State);
        Assert.DoesNotContain(rows, r => string.Equals(r.Name, "sandbox:attended", StringComparison.Ordinal));
    }

    // why: a code node and a launch outside the profile are sandboxed whatever the repos say
    [Fact]
    public async Task A_broken_mechanism_is_still_named_when_the_sandbox_is_off_for_every_repo()
    {
        var checks = new Report();
        var broken = new NoUserManager();

        var rows = await Run(checks, sandbox: broken, settings: OffFor("web"), repos: ["web"]);

        Assert.Equal(0, checks.Runs);
        var row = Assert.Single(rows, IsProbeRow);
        Assert.Equal((CheckState.Fail, "loginctl enable-linger $USER"), (row.State, row.Fix));
    }

    [Fact]
    public async Task One_repo_that_uses_the_sandbox_keeps_the_checks()
    {
        var checks = new Report();

        var rows = await Run(checks, settings: OffFor("web"), repos: ["web", "api"]);

        Assert.Equal(1, checks.Runs);
        Assert.StartsWith("sandbox ready: ", Row(rows, "sandbox").Detail, StringComparison.Ordinal);
    }

    private sealed class NoUserManager : ISandbox
    {
        private readonly PassThroughSandbox _rest = new();

        public Result<SandboxCapabilities> Probe() => SandboxRefusal.For(SindriErrors.LaunchSandboxUnavailable, SandboxReasons.NoUserManager);

        public Result<SandboxPlan> Plan(SandboxRequest request) => _rest.Plan(request);

        public Result<SandboxPlan> PlanProcess(ProcessSandboxRequest request) => _rest.PlanProcess(request);

        public Result<IReadOnlyList<string>> WrapProcess(SandboxPlan plan, IReadOnlyList<string> argv) => _rest.WrapProcess(plan, argv);

        public Task<Result<Unit>> SelfCheck(SandboxPlan plan, CancellationToken ct) => _rest.SelfCheck(plan, ct);

        public Result<IReadOnlyList<string>> Wrap(SandboxPlan plan, IReadOnlyList<string> argv) => _rest.Wrap(plan, argv);

        public void Discard(SandboxPlan plan) => _rest.Discard(plan);
    }

    private sealed class Machine(long ram) : ISandboxMachine
    {
        public long RamBytes => ram;

        public int Cores => 8;
    }

    private sealed class Approved(SandboxSettings? settings, string[] repos) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken)
        {
            if (settings is null)
            {
                return ValueTask.FromResult(Results.Success<LoadedProfile?>(value: null));
            }

            var profile = new SindriProfile(1, "thor", Repos: [.. repos.Select(static r => new RepoEntry(r, "/work/" + r))], Sandbox: settings);
            return ValueTask.FromResult(Results.Success<LoadedProfile?>(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml")));
        }
    }

    internal readonly record struct ErrorDefinitionPair(ErrorDefinition Error, string Reason);

    private sealed class Report(params SandboxBlocker[] blockers) : ISandboxChecks
    {
        public int Runs { get; private set; }

        public ValueTask<SandboxCheckReport> Run(CancellationToken cancellationToken)
        {
            Runs++;
            return ValueTask.FromResult(new SandboxCheckReport(blockers, []));
        }
    }
}
