namespace Aw.Sindri.Core.CardContracts;

/// <summary>What an agent's own transcript says about one conversation; untrusted text (issue 6762).</summary>
/// <param name="Text">The last message, scrubbed and cut like <see cref="IAgentLastMessage"/>'s; null when there is none.</param>
/// <param name="Folder">The folder it began in; null when the transcript names none.</param>
/// <param name="BeganAt">When it began; null when the transcript doesn't say.</param>
public sealed record AgentConversation(string? Text, string? Folder, DateTimeOffset? BeganAt);
