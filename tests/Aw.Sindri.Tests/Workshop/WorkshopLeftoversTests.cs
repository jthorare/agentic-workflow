using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: which processes belong to a run, and what is shown of a run that a crash of Sindri left behind.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkshopLeftoversTests
{
    private const string Run = "0123456789abcdef0123456789abcdef";
    private const int Self = 900;

    [Fact]
    public void A_recorded_number_counts_only_together_with_its_start_time()
    {
        IReadOnlyList<WorkshopProcess> all = [new(10, 1, 10, Started: 5, Marked: false), new(11, 10, 10, Started: 6, Marked: false), new(20, 1, 20, Started: 7, Marked: false)];

        Assert.Equal([10, 11], WorkshopFamily.Of(all, [new WorkshopRunProcess(10, 5), new WorkshopRunProcess(20, 1)], Self).Select(static p => p.Pid).Order());
    }

    [Fact]
    public async Task A_left_run_is_shown_as_stopping_until_its_last_process_is_gone()
    {
        using var home = new TempHome();
        var records = new WorkshopRunRecords(home.Path);
        records.Write(new WorkshopRunRecord(Run, "boot", "demo", "/work/demo", DateTimeOffset.UnixEpoch, [new WorkshopRunProcess(10, 5)]));
        var processes = new StubbornProcess();
        var limits = new WorkshopLimits(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), TimeSpan.Zero, TimeSpan.Zero);
        using var runner = new WorkshopRunner(new WorkshopRunParts(records, processes, new WorkshopPortPool(), new RedactingScrubber(Redactor.Default), limits, TimeProvider.System, new Dictionary<string, string>(StringComparer.Ordinal)));

        Assert.Equal(1, await runner.Recover(TestContext.Current.CancellationToken));
        var left = Assert.Single(runner.List());
        Assert.Equal((WorkshopRunState.Stopping, "Sindri itself ended while the app ran, and some of its processes are still there"), (left.State, left.Detail));
        _ = Assert.Single(records.Read());

        processes.Gone = true;

        Assert.Equal(WorkshopRunState.Crashed, Assert.Single(runner.List()).State);
        Assert.Empty(records.Read());
    }

    private sealed class StubbornProcess : IWorkshopProcesses
    {
        public string Boot => "boot";

        internal bool Gone { get; set; }

        public IReadOnlyList<WorkshopProcess>? Read(string run) => Gone ? [] : [new WorkshopProcess(10, 1, 10, 5, Marked: false)];

        public long? Started(int pid) => Gone ? null : 5;

        public IReadOnlyList<WorkshopListener> Listeners(int port) => [];

        public void Signal(WorkshopProcess process, int signal)
        {
            // it doesn't end
        }
    }
}
