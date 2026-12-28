using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Features.RunDoctor;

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

        var rows = await DoctorParts.Run(parts, _cap, new DoctorPartsOptions(), Ct).AsTask().WaitAsync(_cap, Ct);

        Assert.Equal(["a", "a:more", "b"], rows.Select(r => r.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_part_that_hits_its_time_limit_says_so_in_its_row_and_the_others_answer()
    {
        var never = new TaskCompletionSource<DoctorCheck[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        DoctorPart[] parts = [new("context:map", _ => new ValueTask<DoctorCheck[]>(never.Task)), new("context:store", _ => ValueTask.FromResult<DoctorCheck[]>([Row("context:store")]))];

        var rows = await DoctorParts.Run(parts, TimeSpan.FromMilliseconds(50), new DoctorPartsOptions(), Ct).AsTask().WaitAsync(_cap, Ct);

        Assert.Equal(new DoctorCheck("context:map", CheckState.Warn, "not checked: no answer within 0.05 s", "sindri doctor (AW_LOG_LEVEL=debug sindri doctor shows each check's time)"), rows[0]);
        Assert.Equal(Row("context:store"), rows[1]);
        never.SetResult([]);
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

        var running = DoctorParts.Run(parts, _cap, new DoctorPartsOptions(row => { lock (seen) { seen.Add(row.Name); } }, timer), Ct).AsTask();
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

    private sealed class Times : IPartTimer
    {
        private readonly Lock _gate = new();
        private readonly List<string> _parts = [];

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
        }
    }
}
