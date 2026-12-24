namespace Aw.Sindri.Core.Triage;

/// <summary>What the dispatcher did with one question.</summary>
public enum TriageDispatch
{
    /// <summary>A triage run started.</summary>
    Started,

    /// <summary>A triage run exists for this question already.</summary>
    Deduplicated,

    /// <summary>The question is high-risk: it stays with the owner and no run started.</summary>
    Held,

    /// <summary>No active 'inbox-triage' workflow: the owner answers.</summary>
    NoWorkflow,
}
