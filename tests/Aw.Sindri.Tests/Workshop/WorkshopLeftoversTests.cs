using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Registration;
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
    public async Task A_left_run_is_shown_as_still_running_until_its_last_process_is_gone()
    {
        using var home = new TempHome();
        var records = new WorkshopRunRecords(home.Path);
        records.Write(new WorkshopRunRecord(Run, "boot", "demo", "/work/demo", DateTimeOffset.UnixEpoch, [new WorkshopRunProcess(10, 5)]));
        var processes = new StubbornProcess();
        var limits = new WorkshopLimits(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), TimeSpan.Zero, TimeSpan.Zero);
        using var runner = new WorkshopRunner(new WorkshopRunParts(records, processes, new WorkshopPortPool(), new RedactingScrubber(Redactor.Default), limits, TimeProvider.System, new Dictionary<string, string>(StringComparer.Ordinal)));

        Assert.Equal(1, await runner.Recover(TestContext.Current.CancellationToken));
        var left = Assert.Single(runner.List());
        Assert.Equal((WorkshopRunState.StillRunning, "Sindri itself ended while the app ran; Sindri couldn't end everything it started"), (left.State, left.Detail));
        _ = Assert.Single(records.Read());

        processes.Gone = true;

        Assert.Equal(WorkshopRunState.Crashed, Assert.Single(runner.List()).State);
        Assert.Empty(records.Read());
    }

    [Fact]
    public async Task A_left_run_whose_record_is_damaged_can_be_stopped_by_its_id()
    {
        using var home = new TempHome();
        var folder = Directory.CreateDirectory(Path.Combine(home.Path, "workshop", "runs")).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, Run + ".json"), "{", TestContext.Current.CancellationToken);
        var limits = new WorkshopLimits(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), TimeSpan.Zero, TimeSpan.Zero);
        using var runner = new WorkshopRunner(new WorkshopRunParts(new WorkshopRunRecords(home.Path), new StubbornProcess { Gone = true }, new WorkshopPortPool(), new RedactingScrubber(Redactor.Default), limits, TimeProvider.System, new Dictionary<string, string>(StringComparer.Ordinal)));
        _ = await runner.Recover(TestContext.Current.CancellationToken);

        Assert.Equal(WorkshopRunState.Crashed, (await runner.Stop(WorkshopRunId.From(Run), TestContext.Current.CancellationToken)).Value.State);
    }

    [Fact]
    public async Task A_child_that_was_found_while_the_run_was_ended_keeps_it_still_running()
    {
        using var home = new TempHome();
        var records = new WorkshopRunRecords(home.Path);
        records.Write(new WorkshopRunRecord(Run, "boot", "demo", "/work/demo", DateTimeOffset.UnixEpoch, [new WorkshopRunProcess(10, 5)]));
        var processes = new StubbornProcess { Child = true };
        var limits = new WorkshopLimits(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), TimeSpan.Zero, TimeSpan.FromMilliseconds(150));
        using var runner = new WorkshopRunner(new WorkshopRunParts(records, processes, new WorkshopPortPool(), new RedactingScrubber(Redactor.Default), limits, TimeProvider.System, new Dictionary<string, string>(StringComparer.Ordinal)));

        _ = await runner.Recover(TestContext.Current.CancellationToken);

        Assert.Equal(WorkshopRunState.StillRunning, Assert.Single(runner.List()).State);
        Assert.Contains(new WorkshopRunProcess(11, 6), Assert.Single(records.Read()).Processes);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(100, false)]
    public async Task A_list_of_processes_that_can_not_be_read_once_does_not_give_up_and_is_never_taken_for_the_end(int blind, bool ended)
    {
        using var process = System.Diagnostics.Process.Start("sleep", "600");
        try
        {
            var real = WorkshopInfrastructureServiceCollectionExtensions.Processes();
            var limits = new WorkshopLimits(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(400));
            var ending = new WorkshopEnding(new DeafProcesses(real) { Blind = blind, Slow = TimeSpan.FromMilliseconds(500) }, limits, TimeProvider.System);

            Assert.Equal(ended, await ending.End(Run, [new WorkshopRunProcess(process.Id, real.Started(process.Id) ?? 0)]));

            Assert.Equal(!ended, real.Started(process.Id) is not null);
        }
        finally
        {
            process.Kill();
        }
    }

    private sealed class StubbornProcess : IWorkshopProcesses
    {
        public string Boot => "boot";

        internal bool Gone { get; set; }

        /// <summary>Gets whether it has a child in a group of its own, and ends itself after the first look.</summary>
        internal bool Child { get; init; }

        private int Looks { get; set; }

        public IReadOnlyList<WorkshopProcess>? Read(string run)
        {
            var parent = new WorkshopProcess(10, 1, 10, 5, Marked: false);
            return Gone ? [] : !Child ? [parent] : Looks++ == 0 ? [parent, new WorkshopProcess(11, 10, 11, 6, Marked: false)] : [new WorkshopProcess(11, 1, 11, 6, Marked: false)];
        }

        public long? Started(int pid) => Gone ? null : 5;

        public IReadOnlyList<WorkshopListener> Listeners(int port) => [];

        public bool Signal(WorkshopProcess process, int signal) => true;   // it doesn't end
    }
}
