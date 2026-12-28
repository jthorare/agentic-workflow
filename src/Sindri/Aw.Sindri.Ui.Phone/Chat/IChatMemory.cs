namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>Port: what one chat keeps of text that may not have arrived, also after the app ends.</summary>
internal interface IChatMemory
{
    /// <summary>Reads what was kept.</summary>
    /// <returns>It, or null.</returns>
    public KeptChat? Load();

    /// <summary>Replaces what is kept.</summary>
    /// <param name="chat">The new content; an empty one removes it.</param>
    public void Save(KeptChat chat);

    /// <summary>Replaces what is kept, for a change that a person is still typing: it may wait a moment.</summary>
    /// <param name="chat">The new content; an empty one removes it.</param>
    public void SaveSoon(KeptChat chat) => Save(chat);

    /// <summary>Keeps what still waits, before it returns.</summary>
    public void Flush()
    {
    }
}
