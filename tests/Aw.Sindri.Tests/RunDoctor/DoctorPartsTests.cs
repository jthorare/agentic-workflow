using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Features.RunDoctor;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.RunDoctor;

/// <summary>The parts of a doctor pass run side by side, each with its own time limit (issue 6585).</summary>
[Lane(TestLane.Unit)]
public sealed class DoctorPartsTests
{
    private static readonly TimeSpan _cap = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DoctorCheck Row(string name) => new(name, CheckState.Ok, "ok", Fix: null);

    [Fact]
    public async Task Parts_run_side_by_side_and_their_rows_keep_the_parts_order()
    {
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DoctorPart[] parts =
        [
            new("a", async ct => { first.SetResult(); await second.Task.WaitAsync(ct); return [Row("a"), Row("a:more")]; }),   // why: each waits for the other's start, so a pass that runs them in a row never ends
            new("b", async ct => { second.SetResult(); await first.Task.WaitAsync(ct); return [Row("b")]; }),
        ];

        var rows = await DoctorParts.Run(parts, _cap, Unhurried(), Ct).AsTask().WaitAsync(_cap, Ct);

        Assert.Equal(["a", "a:more", "b"], rows.Select(r => r.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_part_that_hits_its_time_limit_says_so_in_its_row_and_the_others_answer()
    {
        var never = new TaskCompletionSource<DoctorCheck[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        DoctorPart[] parts = [new("context:map", _ => new ValueTask<DoctorCheck[]>(never.Task)), new("context:store", _ => ValueTask.FromResult<DoctorCheck[]>([Row("context:store")]))];
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var timer = new Times();

        var running = DoctorParts.Run(parts, TimeSpan.FromMilliseconds(50), new DoctorPartsOptions(Timer: timer) { Clock = clock }, Ct).AsTask();
        await timer.First.WaitAsync(_cap, TimeProvider.System, Ct);   // why: the limit passes only after the quick part has answered, however long that took
        clock.Advance(TimeSpan.FromMilliseconds(50));
        var rows = await running.WaitAsync(_cap, TimeProvider.System, Ct);

        Assert.Equal(new DoctorCheck("context:map", CheckState.Warn, "not checked: no answer within 0.05 s", "sindri doctor (AW_LOG_LEVEL=debug sindri doctor shows each check's time)") { ElapsedMs = 50 }, rows[0]);
        Assert.Equal(Row("context:store") with { ElapsedMs = 0 }, rows[1]);
        never.SetResult([]);
    }

    // why: the answer and the limit can both be there when the wait ends; the answer is what a person asked for
    [Fact]
    public async Task An_answer_that_is_there_at_the_limit_is_used()
    {
        var rows = await DoctorParts.AtTheLimit(Task.FromResult<DoctorCheck[]>([Row("context:store")]), Row("not checked"));

        Assert.Equal([Row("context:store")], rows);
    }

    [Fact]
    public async Task A_part_that_ended_in_its_own_timeout_at_the_limit_gives_that_error()
    {
        var own = new TimeoutException("the store's own");

        var thrown = await Assert.ThrowsAsync<TimeoutException>(async () => await DoctorParts.AtTheLimit(Task.FromException<DoctorCheck[]>(own), Row("not checked")));

        Assert.Same(own, thrown);
    }

    [Fact]
    public async Task A_row_is_handed_on_once_every_part_before_it_has_answered_and_each_part_is_timed()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lastDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var seen = new List<string>();
        var timer = new Times();
        DoctorPart[] parts =
        [
            new("first", _ => ValueTask.FromResult<DoctorCheck[]>([Row("first")])),
            new("held", async ct => { await held.Task.WaitAsync(ct); return [Row("held")]; }),
            new("last", _ => { lastDone.SetResult(); return ValueTask.FromResult<DoctorCheck[]>([Row("last")]); }),
        ];

        var running = DoctorParts.Run(parts, _cap, new DoctorPartsOptions(row => { lock (seen) { seen.Add(row.Name); } }, timer) { Clock = new FakeTimeProvider(KnownInstants.Epoch) }, Ct).AsTask();
        await lastDone.Task.WaitAsync(_cap, Ct);
        string[] early;
        lock (seen)
        {
            early = [.. seen];
        }

        held.SetResult();
        _ = await running.WaitAsync(_cap, Ct);

        Assert.DoesNotContain("held", early, StringComparer.Ordinal);
        Assert.DoesNotContain("last", early, StringComparer.Ordinal);   // why: "last" is done but must not print before "held"
        Assert.Equal(["first", "held", "last"], seen, StringComparer.Ordinal);
        Assert.Equal(["first", "held", "last"], timer.Parts.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_part_is_named_as_running_until_it_answers()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var running = new RunningChecks(clock);
        var timer = new Times();
        DoctorPart[] parts =
        [
            new("held", async ct => { await held.Task.WaitAsync(ct); return [Row("held")]; }),
            new("quick", _ => ValueTask.FromResult<DoctorCheck[]>([Row("quick")])),
        ];

        var pass = DoctorParts.Run(parts, _cap, new DoctorPartsOptions(Timer: timer) { Clock = clock, Running = running }, Ct).AsTask();
        await timer.First.WaitAsync(_cap, TimeProvider.System, Ct);
        var meanwhile = running.Now();
        held.SetResult();
        _ = await pass.WaitAsync(_cap, TimeProvider.System, Ct);

        Assert.Equal(["held"], meanwhile.Select(c => c.Name), StringComparer.Ordinal);   // why: "quick" is done; its row waits its turn, and it must not be blamed for the wait
        Assert.Empty(running.Now());
    }

    // a clock nobody moves: no part of these tests can meet its limit
    private static DoctorPartsOptions Unhurried() => new() { Clock = new FakeTimeProvider(KnownInstants.Epoch) };

    private sealed class Times : IPartTimer
    {
        private readonly Lock _gate = new();
        private readonly List<string> _parts = [];

        private readonly TaskCompletionSource _first = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task First => _first.Task;

        public IReadOnlyList<string> Parts
        {
            get
            {
                lock (_gate)
                {
                    return [.. _parts];
                }
            }
        }

        public void Took(string part, long elapsedMilliseconds)
        {
            lock (_gate)
            {
                _parts.Add(part);
            }

            _ = _first.TrySetResult();
        }
    }
}
