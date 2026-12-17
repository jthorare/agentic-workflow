using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Views.Agents;

#pragma warning disable MA0182 // why: ShellWindow.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>The session sheet inside the shell's sheet: directory, attach and terminal actions.</summary>
internal sealed partial class SessionSheetView : UserControl
{
    public SessionSheetView()
    {
        InitializeComponent();
    }

    private void OnOpenDirectory(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SessionSheetViewModel sheet && TopLevel.GetTopLevel(this) is { } top)
        {
            _ = OpenDirectory(top, sheet, sheet.WorkingDirectory);
        }
    }

    // Resolve a folder only after the click. Never pass a served string to the URI launcher or open a file.
    private static async Task OpenDirectory(TopLevel top, SessionSheetViewModel sheet, string path)
    {
        var opened = false;
        try
        {
            if (IsLocalFolderPath(path))
            {
                using var folder = await top.StorageProvider.TryGetFolderFromPathAsync(AvaloniaLauncher.FileUri(path)).ConfigureAwait(true);
                opened = folder is not null && await top.Launcher.LaunchFileAsync(folder).ConfigureAwait(true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or UriFormatException or IOException
            or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            // The path may have disappeared or the desktop may refuse to open it.
        }

        sheet.DirectoryOpened(path, opened);
    }

    internal static bool IsLocalFolderPath(string path) =>
        Path.IsPathFullyQualified(path) && !path.StartsWith("//", StringComparison.Ordinal) && !path.StartsWith(@"\\", StringComparison.Ordinal)
        && !Path.TrimEndingDirectorySeparator(path).EndsWith(".app", StringComparison.OrdinalIgnoreCase);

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
