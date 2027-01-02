using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Why Auto-move left a card where it is (issue 5567), shown on the card until it moves again.</summary>
/// <param name="Reason">The reason's code ('moved-by-person', 'hands-off', 'binding-changed', 'chain-stopped' and the like).</param>
/// <param name="Text">The reason as one sentence for the person.</param>
/// <param name="At">When it was decided.</param>
/// <param name="Run">The run that ended, or null when a move and not a run was looked at.</param>
public sealed record BoardCardAutoMove(
    string Reason, string Text, DateTimeOffset At, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkflowRunId? Run = null);
