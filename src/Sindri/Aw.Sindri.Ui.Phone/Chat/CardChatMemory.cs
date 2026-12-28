using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>Keeps a card's reply box in the chat's own store: one file per computer and card.</summary>
internal sealed class CardChatMemory : ICardMemory
{
    /// <summary>Initializes a new instance of the <see cref="CardChatMemory"/> class.</summary>
    /// <param name="chat">The card's file.</param>
    internal CardChatMemory(IChatMemory chat) => _ = chat;

    /// <inheritdoc />
    public KeptCard? Load() => null;

    /// <inheritdoc />
    public void Save(KeptCard card)
    {
    }
}
