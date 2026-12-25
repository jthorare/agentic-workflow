namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Port: what a head can lay over the whole app, so that the phone's picture for the app switcher shows nothing of it.</summary>
internal interface ICoverSurface
{
    /// <summary>Puts the keyboard away, now. It isn't part of the app's window, so no cover hides it.</summary>
    public void EndEditing();

    /// <summary>Covers every window, now and without motion: the picture is taken as soon as the app has said that it left.</summary>
    public void Raise();

    /// <summary>Takes the cover away.</summary>
    public void Lower();

    /// <summary>Waits for the screen.</summary>
    /// <returns>Ends at the screen's next refresh.</returns>
    public Task NextTick();
}
