namespace Aw.Sindri.Core.Tunnel;

/// <summary>A process Sindri started, as it is recorded: the pid alone can be reused by the OS, the pid with its start time can't.</summary>
/// <param name="Pid">The process id.</param>
/// <param name="StartedAt">When it started, to the second.</param>
public sealed record ProcessMark(int Pid, DateTimeOffset StartedAt);
