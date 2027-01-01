using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What 'WatchSkillNode' returns (#4915): a finished result read at a turn end or after the session ended, a block-author bug, or a session that ended with neither.</summary>
/// <param name="Session">How the session stands: live when a finished result ended the watch, else how it ended.</param>
/// <param name="Outcome">The outcome the block's map named ('pass', 'resolved'); null when there is no finished result.</param>
/// <param name="Outputs">The block's outputs by key as a JSON object of text; null when there is no finished result.</param>
/// <param name="Failure">'SND-SKILL-00x: &lt;sentence&gt;' when the result is a block-author bug (an unmapped outcome, a missing or bad output); null otherwise.</param>
internal sealed record SkillNodeEnded(AgentSessionState Session, string? Outcome, string? Outputs, string? Failure)
{
    /// <summary>The owner question a session that ended with no finished result had asked (redacted); null otherwise.</summary>
    public string? Question { get; init; }

    /// <summary>Redacted result detail for a lost session. Older watch histories have no detail.</summary>
    public string? LostDetail { get; init; }
}
