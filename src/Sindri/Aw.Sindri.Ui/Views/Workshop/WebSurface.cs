using Avalonia;
using Avalonia.Controls;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Views.Workshop;

/// <summary>The place a web page is drawn in. No page takes it out of the window at once, and that ends the engine's processes. The shell leaves the keys inside it to the page.</summary>
internal sealed class WebSurface : Decorator
{
    /// <summary>The page to show, or null.</summary>
    public static readonly StyledProperty<IWebPage?> PageProperty = AvaloniaProperty.Register<WebSurface, IWebPage?>(nameof(Page));

    static WebSurface()
    {
        _ = PageProperty.Changed.AddClassHandler<WebSurface>(static (surface, _) =>
        {
            surface.Child = null;
            surface.Page?.ShowIn(surface);
        });
    }

    /// <summary>Gets or sets the page to show, or null.</summary>
    public IWebPage? Page
    {
        get => GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }
}
