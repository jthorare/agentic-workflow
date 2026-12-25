using Avalonia;
using Avalonia.Controls;
using Aw.Sindri.Ui.Theme;

namespace Aw.Sindri.Ui.Rendering.Tests.Views;

/// <summary>What the real-font canaries share: a control's box in its window, and a run at another text size.</summary>
internal static class RealFontFit
{
    internal static Rect Box(Window window, Control control) =>
        new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);   // why: the control is in the window

    internal static void Scaled(double scale, Action body)
    {
        var resources = Application.Current!.Resources;   // why: the headless app is running
        TextScale.Apply(resources, scale);
        try
        {
            body();
        }
        finally
        {
            TextScale.Apply(resources, 1.0);
        }
    }
}
