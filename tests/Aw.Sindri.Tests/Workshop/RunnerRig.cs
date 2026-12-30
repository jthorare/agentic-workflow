using System.Diagnostics;
using Aw.Redaction;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Core.Workshop.Otel;
using Aw.Sindri.Core.Workshop.Proxy;
using Aw.Sindri.Infrastructure.Registration;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>A runner over real processes in a throwaway home, and a worktree for its steps. Disposing ends every run, so no test leaves a process.</summary>
internal sealed class RunnerRig : IAsyncDisposable
{
    private readonly TempHome _home = new();
    private readonly List<WorkshopRunner> _runners = [];

    internal RunnerRig()
    {
        Worktree = Directory.CreateDirectory(Path.Combine(_home.RealPath, "tree")).FullName;
    }

    internal string Worktree { get; }

    internal IWorkshopProcesses Processes { get; } = WorkshopInfrastructureServiceCollectionExtensions.Processes();

    /// <summary>A folder beside the worktree, so outside of the repo.</summary>
    internal string Outside => Directory.CreateDirectory(Path.Combine(_home.RealPath, "outside")).FullName;

    internal string Records => Path.Combine(_home.Path, "workshop", "runs");

    /// <summary>A server that answers on its port; <paramref name="first"/> runs before it listens.</summary>
    internal static WorkshopStep Server(string name = "web", string first = "pass", string address = "127.0.0.1", string? settings = null) => new(name, WorkshopStepKind.Server,
        ["python3", "-c", OneLine($"import http.server, os, sys, time\n{first}\nhttp.server.HTTPServer(('{address}', int(sys.argv[1])), http.server.SimpleHTTPRequestHandler).serve_forever()"), "{port}"], Ready: "/", Settings: settings, Open: string.Equals(name, "web", StringComparison.Ordinal));

    // Read the environment before the macOS python3 launcher adds SDKROOT and other development settings.
    internal static WorkshopStep PrintEnvironment(WorkshopStep step) =>
        step with { Run = ["/usr/bin/perl", "-e", "$|=1; print join(',', sort keys %ENV), chr(10); exec @ARGV", "--", .. step.Run] };

    // a step's words hold no line break, so the program's text goes in as a Python string
    private static string OneLine(string program) =>
        "exec('" + program.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal) + "')";

    internal static WorkshopStep Command(string name, params string[] run) => new(name, WorkshopStepKind.Command, run);

    /// <summary>A runner over the same home, as each start of Sindri makes one.</summary>
    internal WorkshopRunner Runner(
        IReadOnlyDictionary<string, string>? environment = null,
        IWorkshopProcesses? processes = null,
        TimeSpan? ready = null,
        TimeSpan? giveUp = null,
        TimeSpan? watch = null,
        IWorkshopProxy? proxy = null,
        IWorkshopOtelReceiver? otel = null)
    {
        var parent = environment ?? new Dictionary<string, string>(StringComparer.Ordinal) { ["PATH"] = Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin" };
        var limits = new WorkshopLimits(TimeSpan.FromSeconds(30), ready ?? TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(1), giveUp ?? TimeSpan.FromSeconds(10)) { Watch = watch ?? TimeSpan.FromMinutes(10) };   // only a test of the watch wants it between its looks
        var runner = new WorkshopRunner(new WorkshopRunParts(new WorkshopRunRecords(_home.Path), processes ?? Processes, new WorkshopPortPool(), new RedactingScrubber(Redactor.Default), limits, TimeProvider.System, parent, Routes: null, Proxy: proxy, Otel: otel));
        _runners.Add(runner);
        return runner;
    }

    internal WorkshopRun Start(WorkshopRunner runner, params WorkshopStep[] steps) => runner.Start(Approved(steps)).Value;

    /// <summary>The steps with a person's approval of them.</summary>
    internal ApprovedWorkshop Approved(params WorkshopStep[] steps)
    {
        var plan = WorkshopPlan.Create(steps, [.. steps.Select(static s => s.Settings).OfType<string>().Distinct(StringComparer.Ordinal).Select(path => WorkshopSettings.Read(Worktree, path).Value)]).Value;
        return ApprovedWorkshop.Of(new WorkshopTarget("demo", Worktree, Worktree), plan, new WorkshopOrigin(Commit: null, Doubt: null), new WorkshopApproval("demo", Worktree, plan.Hash, DateTimeOffset.UnixEpoch, "human:cli")).Value;
    }

    /// <summary>Waits until the run is in one of the states.</summary>
    internal static Task<WorkshopRun> Until(WorkshopRunner runner, WorkshopRunId id, params WorkshopRunState[] states) => Until(runner, id, r => states.Contains(r.State));

    /// <summary>Waits until the run is as wanted.</summary>
    internal static async Task<WorkshopRun> Until(WorkshopRunner runner, WorkshopRunId id, Func<WorkshopRun, bool> wanted)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            var run = runner.List().Single(r => r.Id == id);
            if (wanted(run))
            {
                return run;
            }

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(OperatingSystem.IsMacOS() ? 60 : 30), $"the run is {run.State}: {run.Detail} {string.Join('|', run.Steps.SelectMany(static s => s.Lines))}");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Until everything it started has ended, however it ended.</summary>
    internal static Task<WorkshopRun> Over(WorkshopRunner runner, WorkshopRunId id) => Until(runner, id, WorkshopRunState.Stopped, WorkshopRunState.Crashed, WorkshopRunState.Failed);

    /// <summary>The live processes that carry the run's mark.</summary>
    internal IReadOnlyList<WorkshopProcess> Marked(WorkshopRunId id) => [.. (Processes.Read(id.Value) ?? []).Where(static p => p.Marked)];

    public async ValueTask DisposeAsync()
    {
        foreach (var runner in _runners)
        {
            await runner.StopAll(CancellationToken.None);
            runner.Dispose();
        }

        _home.Dispose();
    }
}
