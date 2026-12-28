namespace Aw.Transcripts.Core.Ports;

/// <summary>What one agent session said last, and where and when its conversation began.</summary>
/// <param name="Text">The scrubbed text the agent wrote after its last tool use; null when it wrote none.</param>
/// <param name="Folder">The folder the conversation began in; null when the transcript names none (Cursor's never do).</param>
/// <param name="BeganAt">The first time in the transcript; null when it has none.</param>
public sealed record AgentReply(string? Text, string? Folder, DateTimeOffset? BeganAt);
