namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Which aw-meta verb a 'meta_gate_run' node runs (D12).</summary>
public enum MetaGateAction
{
    /// <summary>'aw-meta merge-check &lt;pr&gt;': the merge-order checks; reads only.</summary>
    Check = 1,

    /// <summary>'aw-meta gate-run &lt;pr&gt;': the team's gate steps in a gate worktree, with flaky tests rerun.</summary>
    Gate,

    /// <summary>'aw-meta merge-run &lt;pr&gt;': the merge checks, then the merge.</summary>
    Merge,
}
