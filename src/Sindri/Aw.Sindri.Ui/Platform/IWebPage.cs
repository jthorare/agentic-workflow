using Avalonia.Controls;

namespace Aw.Sindri.Ui.Platform;

/// <summary>One open web page. Every member is for the UI thread. It never hands over what the page's own scripts send: that is data from outside, and nothing here acts on it.</summary>
public interface IWebPage
{
    /// <summary>The control that draws the page. The engine's processes start when it enters a window, and end when it leaves.</summary>
    Control Surface { get; }

    /// <summary>What happened to the page, raised on the UI thread.</summary>
    event EventHandler<WebPageEventArgs>? Changed;

    /// <summary>Goes to an address; before the surface is in a window, it is where the page starts.</summary>
    /// <param name="address">The address.</param>
    void Go(Uri address);

    /// <summary>Loads the shown address again.</summary>
    void Reload();

    /// <summary>Goes one page back, when there is one.</summary>
    void Back();

    /// <summary>Goes one page forward, when there is one.</summary>
    void Forward();

    /// <summary>Ends the page. The caller takes <see cref="Surface"/> out of its window first.</summary>
    /// <returns>A task that ends once the engine let the page go, so the window can close.</returns>
    Task Close();
}
