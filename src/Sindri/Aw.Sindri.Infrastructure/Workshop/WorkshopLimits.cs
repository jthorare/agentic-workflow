namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>How long a run waits for its parts.</summary>
/// <param name="Command">The longest a command may take.</param>
/// <param name="Ready">The longest a server may take to answer.</param>
/// <param name="Grace">How long a process has to end after SIGTERM before SIGKILL.</param>
/// <param name="GiveUp">When ending is given up; the run stays listed as still running, can be stopped again, and the next start of Sindri tries too.</param>
internal sealed record WorkshopLimits(TimeSpan Command, TimeSpan Ready, TimeSpan Grace, TimeSpan GiveUp)
{
    /// <summary>Gets how often a ready run looks again at who has its ports.</summary>
    internal TimeSpan Watch { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets the limits Sindri runs with. The give-up is well inside the 30 seconds a host has to stop.</summary>
    internal static WorkshopLimits Default { get; } = new(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(12));
}
