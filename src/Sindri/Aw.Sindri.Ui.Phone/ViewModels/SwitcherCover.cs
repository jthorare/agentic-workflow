using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

#pragma warning disable MA0182 // why: the iPhone head makes it, which the analyzer cannot see
/// <summary>Decides when the app switcher's cover is up. Use it on the UI thread only.</summary>
internal sealed class SwitcherCover
{
    private readonly ICoverSurface _surface;
    private readonly Func<Task> _drawn;

    /// <summary>The rule over a head's cover.</summary>
    /// <param name="surface">The head's cover.</param>
    /// <param name="drawn">Asks for a frame of what the app shows now; ends when that frame has been drawn.</param>
    internal SwitcherCover(ICoverSurface surface, Func<Task> drawn)
    {
        _surface = surface;
        _drawn = drawn;
    }

    /// <summary>The app left the screen.</summary>
    /// <param name="leave">The app's own leaving.</param>
    /// <returns>The task of <paramref name="leave"/>.</returns>
    internal Task Leave(Func<Task> leave)
    {
        _ = (_surface, leave);
        throw new NotSupportedException();
    }

    /// <summary>The app is back on the screen.</summary>
    /// <param name="back">The app's own return.</param>
    /// <returns>Ends when the return ended.</returns>
    internal Task Return(Func<Task> back)
    {
        _ = (_drawn, back);
        throw new NotSupportedException();
    }
}
#pragma warning restore MA0182
