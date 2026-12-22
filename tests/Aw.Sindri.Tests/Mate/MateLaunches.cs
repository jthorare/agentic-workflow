using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Mate;

/// <summary>The launch events of a graph run's agent node.</summary>
internal static class MateLaunches
{
    public static LaunchStarted Started(LaunchId launch, WorkflowRunId run) =>
        new(launch, MatePending.Item(1), LaunchMode.Open, AgentId.From("codex"), SessionId: null, "tab",
            new LaunchViewer("warp", "Warp", ViewerOutcomeKind.Opened, Code: null, Detail: null), [], CatalogSource.Builtin, "sha256:" + new string('a', 64))
        { Run = run.Value };
}
