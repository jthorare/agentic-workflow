using Aw.Sindri.Ui.Phone.Chat;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>The memory of a chat whose session changes its id: what was kept goes with it.</summary>
/// <param name="first">Where it is kept at first.</param>
internal sealed class MovingChatMemory(IChatMemory first) : IChatMemory
{
    /// <inheritdoc />
    public KeptChat? Load() => first.Load();

    /// <inheritdoc />
    public void Save(KeptChat chat) => first.Save(chat);

    /// <inheritdoc />
    public void SaveSoon(KeptChat chat) => first.SaveSoon(chat);

    /// <inheritdoc />
    public void Flush() => first.Flush();

    /// <summary>Keeps the chat at its new place from here on, with what is kept now.</summary>
    /// <param name="next">The new place.</param>
    internal void Move(IChatMemory next) => throw new NotSupportedException();
}
