namespace Aw.Sindri.Core.Mate;

/// <summary>The Mate a message is for: one process, and the terminal it runs in.</summary>
/// <param name="Rex">Its Rex block, or null for its session on Sindri's own tmux server.</param>
/// <param name="Pid">The agent's process id.</param>
/// <param name="StartTicks">The agent's start time: with the pid, the process's identity.</param>
public sealed record MateTarget(MateRexBlock? Rex, int Pid, long StartTicks);
