namespace Aw.Sindri.Ui.ViewModels;

/// <summary>Shared keyboard movement for a two-option tab/segment switcher: Left/Right toggle, Home picks the first option, End picks the second.</summary>
internal static class TwoTabKeys
{
    /// <summary>Applies a directional switcher key when recognized.</summary>
    /// <param name="key">Avalonia key name ("Left", "Right", "Home", "End").</param>
    /// <param name="toggle">Switches to the opposite option.</param>
    /// <param name="pickFirst">Selects the first (Home) option.</param>
    /// <param name="pickSecond">Selects the second (End) option.</param>
    /// <returns>True when the key was handled.</returns>
    internal static bool Move(string key, Action toggle, Action pickFirst, Action pickSecond)
    {
        switch (key)
        {
            case "Left" or "Right":
                toggle();
                return true;
            case "Home":
                pickFirst();
                return true;
            case "End":
                pickSecond();
                return true;
            default:
                return false;
        }
    }
}
