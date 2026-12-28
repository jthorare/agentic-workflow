using Aw.Packets.Core.Model;

namespace Aw.Packets.Core.Checks;

/// <summary>The graph and write-scope rules for a task plan that has no packet around it.</summary>
public static class TaskPlanChecks
{
    /// <summary>Runs PKT-GRAPH-001/002 and PKT-SCOPE-001/002.</summary>
    /// <param name="plan">The tasks.</param>
    /// <param name="files">The repo's files at the base commit.</param>
    /// <param name="sharedFiles">Globs whose files don't count for the overlap rule.</param>
    /// <returns>One result per rule that passed, and one per failure.</returns>
    public static IReadOnlyList<CheckResult> Run(TaskPlan plan, IReadOnlySet<string> files, IReadOnlyList<string> sharedFiles)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(sharedFiles);
        var checks = new CheckList();
        StructureChecks.Graph(plan, checks);
        ScopeChecks.Scopes(plan, files, "the base commit", sharedFiles, checks);
        return checks.Results;
    }
}
