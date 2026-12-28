using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Views.Layout;

/// <summary>What a sheet's body finds of the shell around it. The shell view places the sheets, so a sheet that named the shell view's type would close a namespace cycle.</summary>
internal static class SheetHost
{
    /// <summary>The shell view's own sheet title: a phone's top level does not share the view's names, as the shell window does.</summary>
    /// <param name="body">The sheet's body.</param>
    /// <returns>The title, or null outside a shell.</returns>
    internal static Control? Title(Control body) =>
        body.GetVisualAncestors().OfType<Control>().Select(static a => NameScope.GetNameScope(a)?.Find("SheetTitle")).OfType<Control>().FirstOrDefault();

    /// <summary>The shell the sheet is open in.</summary>
    /// <param name="body">The sheet's body.</param>
    /// <returns>The shell, or null outside one.</returns>
    internal static ShellViewModel? Shell(Control body) =>
        body.GetVisualAncestors().OfType<Control>().Select(static a => a.DataContext).OfType<ShellViewModel>().FirstOrDefault();
}
