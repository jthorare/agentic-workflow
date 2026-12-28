using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>Keeps a card's reply box in the chat's own store: one file per computer and card.</summary>
internal sealed class CardChatMemory : ICardMemory
{
    private readonly IChatMemory _chat;

    /// <summary>Initializes a new instance of the <see cref="CardChatMemory"/> class.</summary>
    /// <param name="chat">The card's file.</param>
    internal CardChatMemory(IChatMemory chat) => _chat = chat;

    /// <inheritdoc />
    public KeptCard? Load() => _chat.Load() is { } kept
        ? new KeptCard(kept.Draft, kept.TypedFor, [.. kept.Messages.Select(static m => m.Card).OfType<KeptCardTry>()])
        : null;

    /// <inheritdoc />
    // why: the store's time of a try and its mark are the chat's; a card's row needs neither
    public void Save(KeptCard card) => _chat.Save(new KeptChat(
        card.Draft, card.TypedFor, Conversation: null, [.. card.Tries.Select(static t => new KeptMessage(t.Id, t.Text, Tried: default, Mark: null, CanRetry: true, Card: t))]));
}
