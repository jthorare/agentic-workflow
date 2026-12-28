namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Port: what one card's reply box keeps over a restart. iOS can end the app in the middle of a send.</summary>
internal interface ICardMemory
{
    /// <summary>Reads what was kept.</summary>
    /// <returns>It, or null when nothing was.</returns>
    public KeptCard? Load();

    /// <summary>Keeps it in place of what was there. Nothing to keep removes it.</summary>
    /// <param name="card">What to keep.</param>
    public void Save(KeptCard card);
}
