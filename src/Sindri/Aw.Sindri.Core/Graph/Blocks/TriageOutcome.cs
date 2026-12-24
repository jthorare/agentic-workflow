namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What the triage did with a question.</summary>
public enum TriageOutcome
{
    /// <summary>The question was answered.</summary>
    Answered,

    /// <summary>The question is high-risk: it stays with the owner.</summary>
    Held,
}
