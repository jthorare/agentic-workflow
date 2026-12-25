using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Views.Projects;

#pragma warning disable MA0182 // why: ProjectSheetView.axaml places it, which the analyzer cannot see
/// <summary>The owner's notes in the project's sheet: Edit notes opens the box with focus in it, Save and Cancel close it, Reload takes the newer notes after a 409.</summary>
internal sealed partial class ProjectNotesEditor : UserControl
{
    public ProjectNotesEditor()
    {
        InitializeComponent();
        // The boundary of the notes area: Enter, Space and a press are the area's own (a newline, a space, a click into the box or on Save), so they stop here.
        // Tab and the arrows pass: Tab is how focus reaches Save and Cancel.
        ProjectNotesArea.AddHandler(KeyDownEvent, OnAreaKey, RoutingStrategies.Bubble, handledEventsToo: true);
        ProjectNotesArea.AddHandler(PointerPressedEvent, StopPointer, RoutingStrategies.Bubble, handledEventsToo: true);
        ProjectNotesArea.AddHandler(PointerReleasedEvent, StopPointer, RoutingStrategies.Bubble, handledEventsToo: true);
        ProjectNotesArea.AddHandler(TappedEvent, StopPointer, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private void OnAreaKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && DataContext is ProjectCardViewModel { IsEditing: true } card)
        {
            e.Handled = true;
            if (card.IsSaving || !string.Equals(card.Draft, card.NotesText, StringComparison.Ordinal))
            {
                return;   // why: Escape never drops typed text, nor the text of a save that may still fail; Cancel does
            }

            card.CancelEdit();
            Dispatcher.UIThread.Post(() => _ = ProjectNotesEdit.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }
    }

    private static void StopPointer(object? sender, RoutedEventArgs e) => e.Handled = true;

    /// <summary>Edit notes was pressed and the sheet around this area decides what opens (#4702 item 8); with no handler the row's notes box opens.</summary>
    internal event EventHandler? EditPressed;

    /// <summary>Puts focus in the notes box.</summary>
    internal void FocusBox() => _ = ProjectNotesBox.Focus();

    private void OnEdit(object? sender, RoutedEventArgs e)
    {
        if (EditPressed is { } pressed)
        {
            pressed(this, EventArgs.Empty);
        }
        else if (DataContext is ProjectCardViewModel card)
        {
            card.BeginEdit();
            _ = ProjectNotesBox.Focus();
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => (DataContext as ProjectCardViewModel)?.CancelEdit();

    private void OnSave(object? sender, RoutedEventArgs e) => _ = (DataContext as ProjectCardViewModel)?.Save(CancellationToken.None);

    private void OnReload(object? sender, RoutedEventArgs e) => _ = (DataContext as ProjectCardViewModel)?.Reload(CancellationToken.None);
}
#pragma warning restore MA0182
