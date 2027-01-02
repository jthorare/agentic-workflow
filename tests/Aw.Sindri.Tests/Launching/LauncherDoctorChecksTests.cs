using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Launching;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Launch;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Launching;

/// <summary>The doctor's launcher line: what "run `sindri doctor`" in the launch copy leads to (UI spec E-1): the probe's age, the requests past their deadline and the last failure code.</summary>
[Lane(TestLane.Unit)]
public sealed class LauncherDoctorChecksTests
{
    private readonly ViewsHarness _v = new();
    private readonly FixedLaunchSpend _spend = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly FakeSessionHost _host = new();
    private ILaunchViews? _launches;

    private async Task<string> Line() => (await Rows()).Single(static r => string.Equals(r.Name, "launcher", StringComparison.Ordinal)).Detail;

    private async Task<IReadOnlyList<DoctorCheck>> Rows()
    {
        var report = new LaunchShowReport("Print", "detected", "/home/demo/launcher.json", [], []);
        var setup = new ScriptedLaunchSetup(Results.Success(new LaunchInitReport("print", "detected", Path: null, Json: "{}")), Results.Success(report));
        var reader = new LaunchTargetsReader(_v.Slice.Store, _v.Slice.Events, _v.Slice.Profiles, _spend, _v.Progress);
        var checks = new LauncherDoctorChecks(setup, _launches ?? new LaunchViews(_v.Views), reader, _host, _v.Slice.Clock);
        return await checks.Run(Token);
    }

    [Theory]
    [InlineData(TmuxProblem.NotInstalled, null, CheckState.Fail)]
    [InlineData(TmuxProblem.TooOld, "3.0", CheckState.Fail)]
    [InlineData(TmuxProblem.Broken, null, CheckState.Fail)]
    [InlineData(TmuxProblem.NoAnswer, null, CheckState.Warn)]   // why: the next start may work
    public async Task A_tmux_that_cannot_run_an_agent_has_a_row_in_the_cards_words(string problem, string? version, CheckState state)
    {
        _ = await _v.Slice.HoldLease();
        _host.Probed = new HostFacts(HostKind.Tmux, Present: false, version, problem);
        var words = TmuxProblem.Of(problem, OperatingSystem.IsMacOS());

        var row = (await Rows()).Single(static r => string.Equals(r.Name, "launcher:tmux", StringComparison.Ordinal));

        Assert.Equal((state, words.What + (version is null ? string.Empty : " Found: 3.0."), words.Fix ?? "sindri doctor"), (row.State, row.Detail, row.Fix));
    }

    [Fact]
    public async Task A_tmux_that_works_has_no_row()
    {
        _ = await _v.Slice.HoldLease();

        Assert.DoesNotContain(await Rows(), static r => string.Equals(r.Name, "launcher:tmux", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Before_any_probe_the_line_says_so_and_names_no_failure()
    {
        _ = await _v.Slice.HoldLease();

        var line = await Line();

        Assert.Contains("not probed yet; 0 request(s) past their deadline; last failure none", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unreadable_launches_view_is_said_so_not_counted_as_zero()
    {
        _ = await _v.Slice.HoldLease();
        _launches = new UnreadableLaunches();

        var line = await Line();

        Assert.Contains("launches unreadable", line, StringComparison.Ordinal);
        Assert.DoesNotContain("0 request(s)", line, StringComparison.Ordinal);
    }

    private sealed class UnreadableLaunches : ILaunchViews
    {
        private static readonly Error _broken = KernelErrors.Unavailable.With("views.db is locked");

        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult<Result<LaunchRow?>>(_broken);

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<LaunchRow>>>(_broken);

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<LaunchRow>>>(_broken);

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<LaunchRow>>>(_broken);
    }

    [Fact]
    public async Task The_line_carries_the_probe_age_the_requests_past_their_deadline_and_the_last_failure()
    {
        var grant = await _v.Slice.HoldLease();
        await _v.Item(repo: null);
        var probed = new LaunchProbed(
            new TerminalFacts("print", "Print", Present: true, "detected", ConfigPath: null, Problem: null, Detail: null),
            new HostFacts(HostKind.Tmux, Present: true, "3.4", Problem: null), [], []);
        _ = await _v.Slice.Store.Append(_v.Slice.Events.Entry(EventTypes.LaunchProbed, probed, "launch.probed:0"), grant, Token);
        await _v.Request(A.FirstLaunchId);   // no outcome, and about to be older than the queue and the start may take
        var failed = LaunchId.From("LCH-" + new string('0', 31) + "7");
        await _v.Request(failed);
        await _v.Fail("SND-LAUNCH-009", launch: failed);
        _v.Slice.Clock.Advance(TimeSpan.FromMinutes(8));

        var line = await Line();

        Assert.Contains("probed 8 min ago", line, StringComparison.Ordinal);
        Assert.Contains("1 request(s) past their deadline", line, StringComparison.Ordinal);
        Assert.Contains("last failure SND-LAUNCH-009", line, StringComparison.Ordinal);
    }
}
