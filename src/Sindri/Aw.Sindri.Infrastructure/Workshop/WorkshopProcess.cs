namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>A live process of this user.</summary>
/// <param name="Pid">Its id.</param>
/// <param name="Parent">Its parent's id.</param>
/// <param name="Group">Its session on Linux, its process group on macOS. Each step leads one of its own.</param>
/// <param name="Started">When it started, in the unit of the system; with the id it names one process, because ids are used again.</param>
/// <param name="Marked">Whether its environment holds the run's id.</param>
internal sealed record WorkshopProcess(int Pid, int Parent, int Group, long Started, bool Marked);
