using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>
/// The desktop's shell window (UI spec §3.2): a title, a size and the bounds it hands the view model to remember, around
/// <see cref="ShellView"/>, which is the shell. Nothing else lives here, so a head with one view shows the same shell.
/// </summary>
internal sealed partial class ShellWindow : Window
{
    public ShellWindow()
    {
        InitializeComponent();

        // The shell's parts are named in the view's scope; the window answers for the same names, so Get<T>("Page") on the window still finds them.
        NameScope.SetNameScope(this, NameScope.GetNameScope(View) ?? throw new InvalidOperationException("the shell view has no name scope"));
    }

    /// <summary>Where the app puts Settings' view at start-up.</summary>
    internal ContentControl SettingsSlot => View.SettingsSlot;

    /// <summary>The step a key takes through the regions (see <see cref="ShellView.RegionStep"/>).</summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">Its modifiers.</param>
    /// <param name="macOS">Whether the app runs on macOS.</param>
    /// <returns>The step, or null.</returns>
    internal static int? RegionStep(Key key, KeyModifiers modifiers, bool macOS) => ShellView.RegionStep(key, modifiers, macOS);

    /// <summary>Whether a key undoes the toast's action (see <see cref="ShellView.IsToastUndoKey"/>).</summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">Its modifiers.</param>
    /// <param name="macOS">Whether the app runs on macOS.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsToastUndoKey(Key key, KeyModifiers modifiers, bool macOS) => ShellView.IsToastUndoKey(key, modifiers, macOS);

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        View.HostOpened();
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        if (DataContext is ShellViewModel { Window: { } bounds })
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = PixelPoint.FromPoint(new Point(bounds.X, bounds.Y), DesktopScaling);
            Width = bounds.Width;
            Height = bounds.Height;
        }

        base.OnDataContextChanged(e);
    }

    /// <inheritdoc />
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        RememberBounds();
        base.OnClosing(e);
    }

    /// <summary>Hands the window's bounds to the view model to remember (on closing, and before the app ends).</summary>
    internal void RememberBounds()
    {
        var at = Position.ToPoint(DesktopScaling);
        (DataContext as ShellViewModel)?.RememberWindow(new WindowBounds(at.X, at.Y, ClientSize.Width, ClientSize.Height));
    }
}
