using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Features.RunDoctor;

namespace Aw.Sindri.Tests.RunDoctor;

[Lane(TestLane.Unit)]
public sealed class WithMoreChecksTests
{
    private static readonly DoctorCheck _ok = new("lease", CheckState.Ok, "free", Fix: null);

    private static readonly TimeSpan _cap = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task More_rows_follow_the_core_rows_in_registration_order_and_the_exit_rule_covers_them_all()
    {
        var doctor = new WithMoreChecks(new Core([_ok], exitCode: 0),
            [new More(new DoctorCheck("context:map", CheckState.Ok, "ok", Fix: null)), new More(new DoctorCheck("context:mcp-scope", CheckState.Warn, "026", "remove it"))]);

        var report = (await doctor.Handle(new RunDoctorRequest(), TestContext.Current.CancellationToken)).Value;

        Assert.Equal(["lease", "context:map", "context:mcp-scope"], report.Checks.Select(c => c.Name), StringComparer.Ordinal);
        Assert.Equal(1, report.ExitCode);   // why: a warn from the appended rows, though the core alone exited 0
    }

    [Fact]
    public async Task A_fail_in_the_appended_rows_exits_2()
    {
        var doctor = new WithMoreChecks(new Core([_ok], exitCode: 0), [new More(new DoctorCheck("context:sources", CheckState.Fail, "011", "status"))]);

        Assert.Equal(2, (await doctor.Handle(new RunDoctorRequest(), TestContext.Current.CancellationToken)).Value.ExitCode);
    }

    [Fact]
    public async Task A_core_error_passes_through_and_no_more_checks_run()
    {
        var more = new More(_ok);
        var doctor = new WithMoreChecks(new Core(SindriErrors.ProfileMissing.With("x")), [more]);

        var report = await doctor.Handle(new RunDoctorRequest(), TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.ProfileMissing.Code, report.Error.Code);
        Assert.False(more.Ran);
    }

    [Fact]
    public async Task The_check_classes_run_at_the_same_time()
    {
        var first = new Waits("first");
        var second = new Waits("second");
        first.Other = second.Started;
        second.Other = first.Started;   // why: each waits for the other to start, so a pass that ran them one after another would never end
        var doctor = new WithMoreChecks(new Core([_ok], exitCode: 0), [first, second]);

        var report = (await doctor.Handle(new RunDoctorRequest(), TestContext.Current.CancellationToken).AsTask().WaitAsync(_cap, TestContext.Current.CancellationToken)).Value;

        Assert.Equal(["lease", "first", "second"], report.Checks.Select(c => c.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_core_row_that_the_core_handed_on_itself_is_not_handed_on_twice()
    {
        var seen = new List<string>();
        var views = new DoctorCheck("views", CheckState.Ok, "ok", Fix: null);
        var doctor = new WithMoreChecks(new HandsOn(first: _ok, then: views), [new More(new DoctorCheck("later", CheckState.Ok, "ok", Fix: null))]);

        var report = (await doctor.Handle(new RunDoctorRequest { OnRow = row => seen.Add(row.Name) }, TestContext.Current.CancellationToken)).Value;

        Assert.Equal(["lease", "views", "later"], seen, StringComparer.Ordinal);   // why: the core handed "lease" on early (issue 6585); "views" came only in its answer
        Assert.Equal(["lease", "views", "later"], report.Checks.Select(c => c.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_row_waits_for_the_class_before_it_even_when_its_own_class_finished_first()
    {
        var seen = new List<string>();
        var held = new Held();
        var later = new More(new DoctorCheck("later", CheckState.Ok, "ok", Fix: null));
        var doctor = new WithMoreChecks(new Core([_ok], exitCode: 0), [held, later]);

        var handled = doctor.Handle(new RunDoctorRequest { OnRow = row => { lock (seen) { seen.Add(row.Name); } } }, TestContext.Current.CancellationToken).AsTask();
        await later.Done.Task.WaitAsync(_cap, TestContext.Current.CancellationToken);
        lock (seen)
        {
            Assert.Equal(["lease"], seen, StringComparer.Ordinal);   // why: the core row streamed at once; "later" is done but must not print before "held"
        }

        held.Release.SetResult();
        _ = await handled.WaitAsync(_cap, TestContext.Current.CancellationToken);

        Assert.Equal(["lease", "held", "later"], seen, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_harness_probe_runs_in_the_same_pass_and_its_rows_come_last()
    {
        var probeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var check = new Waits("context:map") { Other = probeStarted.Task };   // why: the class finishes only once the probe started, so the probe can't run after the pass
        var doctor = new WithMoreChecks(new Core([_ok], exitCode: 0), [check]);
        var request = new RunDoctorRequest
        {
            Harnesses = _ =>
            {
                probeStarted.SetResult();
                return ValueTask.FromResult<IReadOnlyList<DoctorCheck>>([new DoctorCheck("harness:claude", CheckState.Warn, "re-probed", Fix: null)]);
            },
        };

        var report = (await doctor.Handle(request, TestContext.Current.CancellationToken).AsTask().WaitAsync(_cap, TestContext.Current.CancellationToken)).Value;

        Assert.Equal(["lease", "context:map", "harness:claude"], report.Checks.Select(c => c.Name), StringComparer.Ordinal);
        Assert.Equal(1, report.ExitCode);
    }

    [Fact]
    public async Task A_class_that_throws_becomes_one_fail_row_and_the_others_still_report()
    {
        var doctor = new WithMoreChecks(new Core([_ok], exitCode: 0), [new Throws(), new More(new DoctorCheck("fast", CheckState.Ok, "ok", Fix: null))]);

        var report = (await doctor.Handle(new RunDoctorRequest(), TestContext.Current.CancellationToken)).Value;

        Assert.Equal(["lease", "Throws", "fast"], report.Checks.Select(c => c.Name), StringComparer.Ordinal);
        Assert.Equal(CheckState.Fail, report.Checks[1].State);
        Assert.Contains("InvalidOperationException", report.Checks[1].Detail, StringComparison.Ordinal);
        Assert.Equal(2, report.ExitCode);
    }

    [Fact]
    public async Task Every_added_row_says_how_long_its_class_took_and_a_core_row_keeps_its_own_time()
    {
        var doctor = new WithMoreChecks(new Core([_ok with { ElapsedMs = 7 }], exitCode: 0),
            [new More(new DoctorCheck("untimed", CheckState.Ok, "ok", Fix: null)), new Throws()]);

        var rows = (await doctor.Handle(new RunDoctorRequest(), TestContext.Current.CancellationToken)).Value.Checks;

        Assert.Equal(7, rows[0].ElapsedMs);
        _ = Assert.NotNull(rows[1].ElapsedMs);
        _ = Assert.NotNull(rows[2].ElapsedMs);   // why: a class that threw took time too
    }

    [Fact]
    public async Task Every_added_check_is_named_as_running_until_it_ends()
    {
        var running = new RunningChecks(TimeProvider.System);
        var held = new Held();
        IReadOnlyList<RunningCheck> meanwhile = [];
        var doctor = new WithMoreChecks(new Core([_ok], exitCode: 0), [held]);
        var request = new RunDoctorRequest
        {
            Running = running,
            Harnesses = _ =>
            {
                meanwhile = running.Now();
                held.Release.SetResult();
                return ValueTask.FromResult<IReadOnlyList<DoctorCheck>>([]);
            },
        };

        _ = await doctor.Handle(request, TestContext.Current.CancellationToken).AsTask().WaitAsync(_cap, TestContext.Current.CancellationToken);

        Assert.Equal(["held", "harnesses"], meanwhile.Select(c => c.Name), StringComparer.Ordinal);
        Assert.Empty(running.Now());
    }

    [Fact]
    public async Task A_check_that_throws_is_not_left_as_running()
    {
        var running = new RunningChecks(TimeProvider.System);

        _ = await new WithMoreChecks(new Core([_ok], exitCode: 0), [new Throws()]).Handle(new RunDoctorRequest { Running = running }, TestContext.Current.CancellationToken);

        Assert.Empty(running.Now());
    }

    [Theory]
    [InlineData("SandboxDoctorChecks", "sandbox")]
    [InlineData("GitHubPlacesDoctorChecks", "github places")]
    [InlineData("OnyxLeftoverDoctor", "onyx leftover")]
    [InlineData("harnesses", "harnesses")]
    public void A_class_is_named_in_plain_words(string type, string words) => Assert.Equal(words, WithMoreChecks.Words(type));

    private sealed class Waits(string name) : IDoctorChecks
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => _started.Task;

        public Task Other { get; set; } = Task.CompletedTask;

        public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
        {
            _started.SetResult();
            await Other.WaitAsync(cancellationToken).ConfigureAwait(false);
            return [new DoctorCheck(name, CheckState.Ok, "ok", Fix: null)];
        }
    }

    private sealed class Held : IDoctorChecks
    {
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
        {
            await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return [new DoctorCheck("held", CheckState.Ok, "ok", Fix: null)];
        }
    }

    private sealed class Throws : IDoctorChecks
    {
        public ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken) => throw new InvalidOperationException("broken");
    }

    /// <summary>A core that hands its first row on by itself and answers with both.</summary>
    private sealed class HandsOn(DoctorCheck first, DoctorCheck then) : IService<RunDoctorRequest, RunDoctorResponse>
    {
        public ValueTask<Result<RunDoctorResponse>> Handle(RunDoctorRequest request, CancellationToken cancellationToken)
        {
            request.OnRow?.Invoke(first);
            return ValueTask.FromResult<Result<RunDoctorResponse>>(new RunDoctorResponse([first, then], 0));
        }
    }

    private sealed class Core : IService<RunDoctorRequest, RunDoctorResponse>
    {
        private readonly Result<RunDoctorResponse> _answer;

        public Core(IReadOnlyList<DoctorCheck> checks, int exitCode)
        {
            _answer = new RunDoctorResponse(checks, exitCode);
        }

        public Core(Error error)
        {
            _answer = error;
        }

        public ValueTask<Result<RunDoctorResponse>> Handle(RunDoctorRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(_answer);
    }

    private sealed class More(DoctorCheck row) : IDoctorChecks
    {
        public bool Ran { get; private set; }

        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
        {
            Ran = true;
            _ = Done.TrySetResult();
            return ValueTask.FromResult<IReadOnlyList<DoctorCheck>>([row]);
        }
    }
}
