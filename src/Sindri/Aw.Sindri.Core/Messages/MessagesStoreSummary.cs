namespace Aw.Sindri.Core.Messages;

/// <summary>What messages.db holds (messages spec §8.1): counts only, so a session may read it.</summary>
/// <param name="Conversations">The conversations.</param>
/// <param name="Messages">The messages.</param>
/// <param name="Gaps">The gap markers across every conversation.</param>
public sealed record MessagesStoreSummary(int Conversations, int Messages, int Gaps);
