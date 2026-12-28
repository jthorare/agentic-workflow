namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>The process that is meant to get what is typed into a tmux session.</summary>
/// <param name="TmuxSession">The session's name on Sindri's own server.</param>
/// <param name="Pid">The agent's process.</param>
/// <param name="StartTicks">When that process started, which tells a reused pid apart.</param>
internal sealed record TypingTarget(string TmuxSession, int Pid, long StartTicks);
