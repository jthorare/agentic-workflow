namespace Aw.Sindri.Core.Messages;

/// <summary>Where one conversation's local read pointer goes (messages spec §8.2, the conversations table's read_ts): a local write, never Slack's value.</summary>
/// <param name="Conversation">The Slack conversation.</param>
/// <param name="Ts">The ts the pointer moves to.</param>
public sealed record ReadMark(string Conversation, MessageTs Ts);
