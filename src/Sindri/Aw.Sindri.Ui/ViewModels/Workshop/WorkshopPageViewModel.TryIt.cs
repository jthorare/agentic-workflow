namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The Workshop page (continued): the app that "Try it" started (issue 7050).</summary>
internal sealed partial class WorkshopPageViewModel
{
    /// <summary>"Try it" on a card (issue 7050), or null when nobody can start an app.</summary>
    public TryItViewModel? TryIt
    {
        get;
        init
        {
            field = value;
            value?.PropertyChanged += (_, _) =>
            {
                OnChanged(nameof(IsEmpty));
                OnChanged(nameof(IsOpenMain));
            };
        }
    }

    /// <summary>Shows the page of an app that "Try it" started; while the Workshop is hidden it opens when it shows again.</summary>
    /// <param name="url">The app's address.</param>
    internal void ShowApp(string url)
    {
        if (LocalAddress.Read(url) is not { } address || !LocalAddress.IsLocal(address))
        {
            return;
        }

        _address = address;
        AddressText = _shownWords = LocalAddress.Words(address);
        if (_isShown && !IsMissing)
        {
            _ = Go(address);
        }
    }

    /// <summary>Takes the page away and forgets its address.</summary>
    internal void Clear()
    {
        _asked++;
        TakeOut();
        _address = null;
        AddressText = _shownWords = string.Empty;
        ShowAll();
    }
}
