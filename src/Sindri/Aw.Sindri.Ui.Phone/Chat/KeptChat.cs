namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>What a chat keeps.</summary>
/// <param name="Draft">The text in the box.</param>
/// <param name="TypedFor">The conversation it was typed for.</param>
/// <param name="Conversation">The conversation the messages were sent into.</param>
/// <param name="Messages">Messages that the transcript doesn't show yet, delivered ones too.</param>
internal sealed record KeptChat(string Draft, string? TypedFor, string? Conversation, IReadOnlyList<KeptMessage> Messages);
