using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The Workshop page (continued): the same app a second time beside the first, each with its own sign-in (parity row 124).</summary>
internal sealed partial class WorkshopPageViewModel
{
    /// <summary>The second page, which the view puts beside the first; null with one sign-in.</summary>
    public IWebPage? Second { get; private set => Set(ref field, value); }

    /// <summary>True while a second sign-in shows.</summary>
    public bool IsTwo => Second is not null;

    /// <summary>True when a second sign-in can be opened or closed.</summary>
    public bool CanSplit => false;

    /// <summary>Opens the second sign-in, or closes it.</summary>
    internal void ToggleSecond()
    {
    }
}
