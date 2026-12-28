namespace Aw.Sindri.Core.Worktrees;

/// <summary>What <see cref="IWorktreeInspector.HeldBy"/> answers that is not a process.</summary>
public static class WorktreeHolders
{
    /// <summary>The look at the processes failed, so nobody can be ruled out and the tree stays. The answer starts with this text and may go on to say what could not be read.</summary>
    public const string Unknown = "Sindri could not look up whether a process works in it; try again";
}
