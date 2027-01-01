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
}
