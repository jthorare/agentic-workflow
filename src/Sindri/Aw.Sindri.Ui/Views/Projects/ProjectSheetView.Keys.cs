using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Views.Projects;

/// <summary>The project sheet's keyboard shortcuts and discard focus (<see cref="ProjectSheetView"/>, continued; #2967).</summary>
internal sealed partial class ProjectSheetView
{
    private static readonly KeyModifiers _command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    private void WireKeys() => AddHandler(KeyDownEvent, OnSheetKeyDown, RoutingStrategies.Tunnel);

    private void WatchKeys(ProjectSheetViewModel? old, ProjectSheetViewModel? now)
    {
        if (old is not null)
        {
            old.KeepEditingFocusRequested -= OnKeepEditingFocus;
            old.EditFormFocusRequested -= OnEditFormFocus;
            old.StateFocusRequested -= OnStateFocus;
        }

        if (now is not null)
        {
            now.KeepEditingFocusRequested += OnKeepEditingFocus;
            now.EditFormFocusRequested += OnEditFormFocus;
            now.StateFocusRequested += OnStateFocus;
        }
    }

    private void OnSheetKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && Sheet is { } sheet)
        {
            e.Handled = TryCommandSave(sheet, e) || TryUnmodifiedKey(sheet, e);
        }
    }

    private static bool TryCommandSave(ProjectSheetViewModel sheet, KeyEventArgs e) =>
        e.Key == Key.S && e.KeyModifiers == _command && SaveByKey(sheet);

    private bool TryUnmodifiedKey(ProjectSheetViewModel sheet, KeyEventArgs e) =>
        e.KeyModifiers == KeyModifiers.None
        && (e.Key == Key.Enter ? IsSingleLineEditBox(e.Source) && SaveEditForm(sheet)
            : !IsInTextBox(e.Source) && SheetKeyName(e.Key) is { } key && sheet.PressSheetKey(key, CancellationToken.None));

    private static bool SaveByKey(ProjectSheetViewModel sheet)
    {
        if (SaveEditForm(sheet))
        {
            return true;
        }

        if (sheet.NotesCard is not { CanSave: true } notes)
        {
            return false;
        }

        _ = notes.Save(CancellationToken.None);
        return true;
    }

    private static bool SaveEditForm(ProjectSheetViewModel sheet)
    {
        if (!sheet.IsEditing || sheet.IsSaving)
        {
            return false;
        }

        _ = sheet.Save(CancellationToken.None);
        return true;
    }

    private bool IsSingleLineEditBox(object? source) =>
        source is Visual visual && visual.FindAncestorOfType<TextBox>(includeSelf: true) is { AcceptsReturn: false } box && ProjectEditForm.IsVisualAncestorOf(box);

    private static bool IsInTextBox(object? source) =>
        source is Visual visual && visual.FindAncestorOfType<TextBox>(includeSelf: true) is not null;

#pragma warning disable IDE0072 // every other key is not a sheet card key
    private static string? SheetKeyName(Key key) => key switch
    {
        Key.S => "S",
        Key.H => "H",
        Key.O => "O",
        Key.Delete or Key.Back => "Delete",
        _ => null,
    };
#pragma warning restore IDE0072

    private void OnKeepEditingFocus(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => _ = this.FindControl<Button>("ProjectKeepEditing")?.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);

    private void OnEditFormFocus(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(FocusEditForm, DispatcherPriority.Loaded);

    private void FocusEditForm()
    {
        if (Sheet?.IsEditing == true)
        {
            _ = ProjectEditForm.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(static b => b is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })?.Focus(NavigationMethod.Tab);
        }
        else if (Sheet?.NotesCard is { IsEditing: true })
        {
            ProjectNotesEditorView.FocusBox();
        }
    }

    private void OnStateFocus(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(FocusStateChip, DispatcherPriority.Loaded);

    private void FocusStateChip()
    {
        List<Button> chips = [.. ProjectStateChips.GetVisualDescendants().OfType<Button>().Where(static b => b is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })];
        _ = (chips.FirstOrDefault(static b => b.Classes.Contains("accent")) ?? chips.FirstOrDefault())?.Focus(NavigationMethod.Tab);
    }

    private void OnKeepEditing(object? sender, RoutedEventArgs e) => Sheet?.KeepEditing();

    private void OnDiscard(object? sender, RoutedEventArgs e) => Sheet?.Discard();
}
