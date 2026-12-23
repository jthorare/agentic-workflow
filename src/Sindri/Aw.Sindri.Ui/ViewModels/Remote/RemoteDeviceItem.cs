namespace Aw.Sindri.Ui.ViewModels.Remote;

/// <summary>One paired device as the card lists it. The row stays while the device does, so a re-read doesn't take focus or a click from it.</summary>
/// <param name="id">The device.</param>
internal sealed class RemoteDeviceItem(string id) : ObservableObject
{
    /// <summary>The device.</summary>
    public string Id { get; } = id;

    /// <summary>Its name, on one line.</summary>
    public string Name { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>When it paired and was last used.</summary>
    public string Detail { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The name, with when it paired while another device has the same one.</summary>
    public string Label { get; private set; } = string.Empty;

    /// <summary>True while the card asks about removing this device.</summary>
    public bool IsAsked { get; set => Set(ref field, value); }

    /// <summary>The remove button's accessible name.</summary>
    public string RemoveName { get; private set => Set(ref field, value); } = string.Empty;

    internal void Update(string name, string detail, string label)
    {
        (Name, Detail, Label) = (name, detail, label);
        RemoveName = "Remove " + label;
    }
}
