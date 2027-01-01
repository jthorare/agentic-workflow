namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>A process a run started, as it is written down.</summary>
/// <param name="Pid">Its id.</param>
/// <param name="Started">When it started (<see cref="WorkshopProcess.Started"/>).</param>
internal sealed record WorkshopRunProcess(int Pid, long Started);
