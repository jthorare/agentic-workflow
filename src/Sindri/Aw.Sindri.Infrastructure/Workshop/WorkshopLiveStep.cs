using System.Diagnostics;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>One step of an open run.</summary>
/// <param name="step">What the file says.</param>
/// <param name="port">The server's port; null for a command.</param>
internal sealed class WorkshopLiveStep(WorkshopStep step, int? port) : IDisposable
{
    /// <summary>Gets what the file says.</summary>
    internal WorkshopStep Step { get; } = step;

    /// <summary>Gets the server's port.</summary>
    internal int? Port { get; } = port;

    /// <summary>Gets the last lines.</summary>
    internal WorkshopOutput Output { get; } = new();

    /// <summary>Gets or sets where it is.</summary>
    internal WorkshopStepState State { get; set; }

    /// <summary>Gets or sets what it ended with by itself.</summary>
    internal int? ExitCode { get; set; }

    /// <summary>Gets when both outputs have been read to their end.</summary>
    internal Task Printed { get; private set; } = Task.CompletedTask;

    /// <summary>Gets the step's process, once it started.</summary>
    internal Process? Process { get; private set; }

    /// <summary>Takes the started process and reads what it prints.</summary>
    /// <param name="process">The process.</param>
    internal void Attach(Process process)
    {
        Process = process;
        process.StandardInput.Close();
        Printed = Task.WhenAll(Output.Read(process.StandardOutput), Output.Read(process.StandardError));
    }

    /// <summary>Waits until the started process ends.</summary>
    /// <returns>What it ended with.</returns>
    internal async Task<int> Exit()
    {
        var process = Process ?? throw new UnreachableException("the step has started");
        await process.WaitForExitAsync().ConfigureAwait(false);
        return process.ExitCode;
    }

    /// <summary>The step as it may be shown.</summary>
    /// <param name="mask">Takes settings and secrets out.</param>
    /// <returns>The step.</returns>
    internal WorkshopRunStep Show(WorkshopMask mask) => new(Step.Name, Step.Kind, State, Port, ExitCode, [.. Output.Last().Select(mask.Show)]);

    /// <summary>Pre-allocates all required step ports and writes the initial run record, returning all ports on failure.</summary>
    internal static (IReadOnlyList<WorkshopLiveStep> Steps, WorkshopRunRecord Record) AllocateAndRecord(WorkshopRunParts parts, WorkshopTarget target, IReadOnlyList<WorkshopStep> steps, string id)
    {
        var live = Allocate(steps, parts.Ports);
        var record = new WorkshopRunRecord(id, parts.Processes.Boot, target.Repo, target.Worktree, parts.Clock.GetUtcNow(), []);
        try
        {
            parts.Records.Write(record);
            return (live, record);
        }
        catch
        {
            parts.Ports.Return(live.Select(static s => s.Port).OfType<int>());
            throw;
        }
    }

    /// <summary>Pre-allocates ports for every step that needs one, returning already-taken ports if allocation fails.</summary>
    /// <param name="steps">The plan steps.</param>
    /// <param name="ports">The port pool.</param>
    /// <returns>Live steps with ports assigned.</returns>
    internal static IReadOnlyList<WorkshopLiveStep> Allocate(IReadOnlyList<WorkshopStep> steps, WorkshopPortPool ports)
    {
        var live = new List<WorkshopLiveStep>(steps.Count);
        try
        {
            foreach (var step in steps)
            {
                var needsPort = step.Kind == WorkshopStepKind.Server || (step.Kind == WorkshopStepKind.App && step.Ready is not null);
                live.Add(new WorkshopLiveStep(step, needsPort ? ports.Take() : null));
            }

            return live;
        }
        catch
        {
            ports.Return(live.Select(static s => s.Port).OfType<int>());
            throw;
        }
    }

    public void Dispose() => Process?.Dispose();
}
