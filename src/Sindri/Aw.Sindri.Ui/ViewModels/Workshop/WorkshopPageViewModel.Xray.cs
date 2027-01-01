namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>X-Ray overlay hook on <see cref="WorkshopPageViewModel"/> (row 122).</summary>
internal sealed partial class WorkshopPageViewModel
{
    /// <summary>The Option/Alt X-Ray trace inspector, or null when no API is attached.</summary>
    public WorkshopXrayViewModel? Xray { get; init; }

    /// <summary>True when X-Ray inspection is available on this page.</summary>
    public bool CanXray => Xray is not null;

    /// <summary>The current page URL shown in the Workshop, or null.</summary>
    internal string? CurrentAddress => _address?.AbsoluteUri;

    /// <summary>Toggles the X-Ray overlay panel.</summary>
    internal void ToggleXray() => _ = Xray?.Toggle();

    /// <summary>Updates whether the Option/Alt key is held over the Workshop page.</summary>
    /// <param name="held">True while Option/Alt is held.</param>
    internal void SetXrayHeld(bool held) => _ = Xray?.SetHeld(held);
}
