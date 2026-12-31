using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>The macOS sources wired to the real tools.</summary>
internal static class MacSessionSources
{
    private static readonly MacToolRunner _tools = new(MacToolRunner.CallBudget);

    /// <summary>The process table over the real ps, lsof and argument block.</summary>
    /// <param name="clock">Ages what is remembered about a process.</param>
    /// <returns>The table.</returns>
    internal static MacProcessTable Table(TimeProvider clock) => new(_tools, new SysctlProcessArguments(), OwnUid.Read(), clock);

    /// <summary>Who works in a worktree, over the real lsof.</summary>
    /// <returns>The look.</returns>
    internal static MacWorktreeHolders Holders() => new(new MacToolRunner(MacToolRunner.CallBudget, takePartial: false), OwnUid.Read());

    /// <summary>The socket table over the real lsof.</summary>
    /// <returns>The table.</returns>
    internal static MacUnixSockets Sockets() => new(_tools, OwnUid.Read());
}
