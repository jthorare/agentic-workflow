namespace Aw.Sindri.Ui.ViewModels.Remote;

/// <summary>One paired device as the card lists it.</summary>
/// <param name="Id">The device.</param>
/// <param name="Name">Its name, on one line.</param>
/// <param name="Detail">When it paired and was last used.</param>
internal sealed record RemoteDeviceItem(string Id, string Name, string Detail)
{
    /// <summary>True while the card asks about removing this device.</summary>
    public bool IsAsked { get; init; }

    /// <summary>The remove button's accessible name.</summary>
    public string RemoveName => "Remove " + Name;
}
