using System.Text.Json.Serialization;

namespace Aw.Sindri.Features.GetEndedSessionMessage;

/// <summary>What a recently ended session said last: the same words and fields as an agent step's last message, without the step.</summary>
/// <param name="State">One of <see cref="EndedMessageStates"/>.</param>
/// <param name="Text">The agent's own words with secrets removed, or null. Untrusted text.</param>
/// <param name="Cut">True when a long message lost its start.</param>
internal sealed record GetEndedSessionMessageResponse(
    string State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Text = null,
    bool Cut = false);
