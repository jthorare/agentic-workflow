using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Views.Agents;

#pragma warning disable MA0182 // why: ShellView.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>The session sheet inside the shell's sheet: directory, attach and terminal actions.</summary>
internal sealed partial class SessionSheetView : UserControl
{
    public SessionSheetView()
    {
        InitializeComponent();
    }

    private void OnOpenDirectory(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SessionSheetViewModel sheet)
        {
            _ = sheet.OpenDirectory();
        }
    }

    private void OnCancelPick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SessionSheetViewModel sheet)
        {
            _ = sheet.CancelPick(CancellationToken.None);
        }
    }

    private void OnFocusTerminal(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SessionSheetViewModel sheet)
        {
            _ = sheet.FocusTerminal(CancellationToken.None);
        }
    }

    private void OnCopyDirectory(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SessionSheetViewModel sheet)
        {
            _ = sheet.CopyDirectory(CancellationToken.None);
        }
    }

    private void OnCopyRef(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SessionSheetViewModel sheet)
        {
            _ = sheet.CopyRef(CancellationToken.None);
        }
    }

    private void OnCopyAttach(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SessionSheetViewModel sheet)
        {
            _ = sheet.CopyAttach(CancellationToken.None);
        }
    }
}
#pragma warning restore MA0182
