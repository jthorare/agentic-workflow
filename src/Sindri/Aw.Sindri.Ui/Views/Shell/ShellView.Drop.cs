using Avalonia.Input;
using Aw.Sindri.Ui.ViewModels.Setup;
using Aw.Sindri.Ui.Views.Setup;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>Window-level folder drop for first-run repo setup (#3049, GitHub Desktop's fallback).</summary>
internal sealed partial class ShellView
{
    private void WatchFolderDrop() { AddHandler(DragDrop.DragOverEvent, OnWindowDragOver); AddHandler(DragDrop.DropEvent, OnWindowDrop); }

    private void OnWindowDragOver(object? sender, DragEventArgs e)
    {
        if (!e.Handled && ActiveRepoForm() is not null && SetupDropPaths.HasFolders(e.DataTransfer)) { (e.DragEffects, e.Handled) = (DragDropEffects.Copy, true); }
    }

    private void OnWindowDrop(object? sender, DragEventArgs e)
    {
        if (!e.Handled && ActiveRepoForm() is { } pair && SetupDropPaths.Extract(e.DataTransfer) is { Length: > 0 } paths)
        {
            pair.Form.DropFolders(paths);
            pair.Step.IsOpen = true;
            Shell?.Setup.RequestChecklist();
            e.Handled = true;
        }
    }

    private (SetupStepViewModel Step, SetupRepoFormViewModel Form)? ActiveRepoForm() =>
        Shell?.Setup.Steps.FirstOrDefault(static s => string.Equals(s.Id, "repo", StringComparison.Ordinal)) is { Repo: { IsAvailable: true } form } step ? (step, form) : null;
}
