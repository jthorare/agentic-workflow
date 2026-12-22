namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>How a 'meta_gate_run' node ended; each is the branch the node leaves by.</summary>
public enum MetaGateOutcome
{
    /// <summary>The check held, the gate passed, or the pull request merged or joined GitHub's merge queue.</summary>
    Passed = 1,

    /// <summary>A check failed, the gate was red or conflicted, or the merge was refused.</summary>
    Failed,

    /// <summary>No aw-meta team gates the repo (or aw-meta is not installed): the workflow goes on with the repo's usual checks.</summary>
    NoTeam,
}
