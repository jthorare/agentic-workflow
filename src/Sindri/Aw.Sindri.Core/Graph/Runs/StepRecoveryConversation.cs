namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>The conversation a recovered step goes on with (teams seam 4).</summary>
public enum StepRecoveryConversation
{
    /// <summary>The old one.</summary>
    Same,

    /// <summary>A new one: the old conversation could not be opened.</summary>
    New,
}
