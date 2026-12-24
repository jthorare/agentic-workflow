using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Views.Layout;

/// <summary>
/// One answer to 'is the app in front' for both lifetimes (#5601). A desktop's window says it itself. A phone's top level is no window, so the head sets <see cref="AwayProperty"/>
/// on the one view when the app goes to the background and clears it on return; every view inside inherits it.
/// </summary>
internal static class AppFront
{
    /// <summary>True while the app is in the background on a top level that is no window.</summary>
    public static readonly AttachedProperty<bool> AwayProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Away", typeof(AppFront), inherits: true);

    /// <summary>Says whether the app <paramref name="view"/> is shown by went to the background.</summary>
    /// <param name="view">The head's one view.</param>
    /// <param name="away">True in the background.</param>
    internal static void SetAway(Control view, bool away) => view.SetValue(AwayProperty, away);

    /// <summary>Whether what <paramref name="view"/> shows is in front of the person now.</summary>
    /// <param name="view">A view.</param>
    /// <returns>True in the active window, or on a phone while the app is not in the background.</returns>
    internal static bool Has(Control view) => TopLevel.GetTopLevel(view) switch
    {
        Window window => window.IsActive,
        null => false,
        _ => !view.GetValue(AwayProperty),
    };
}
