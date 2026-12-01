using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.Views.Workflows;

#pragma warning disable MA0182 // why: WorkflowsPage.axaml places it, which the analyzer cannot see
/// <summary>The workflow editor sheet: Save sends the changed fields, Reload reads the workflow again, Close hides the sheet and returns focus to the Edit button.</summary>
internal sealed partial class WorkflowEditorSheet : UserControl
{
    public WorkflowEditorSheet()
    {
        InitializeComponent();
        // The "/" picker (#3033) reads the fields' text boxes from here: the boxes are made by the field template, one per field
        AddHandler(TextInputEvent, OnFieldTextInput, RoutingStrategies.Bubble, handledEventsToo: true);   // after the box took the character, so the text and caret are final
        AddHandler(TextBox.TextChangedEvent, OnFieldTextChanged, RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, OnPickerKey, RoutingStrategies.Tunnel);   // before the box moves its caret on Up and Down or takes Enter
        AddHandler(GotFocusEvent, OnFieldFocused, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private static (TextBox Box, ConfigFieldViewModel Field)? FieldBox(object? source) =>
        (source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true) is { DataContext: ConfigFieldViewModel field } box ? (box, field) : null;

    private static void OnFieldTextInput(object? sender, TextInputEventArgs e)
    {
        if (string.Equals(e.Text, "/", StringComparison.Ordinal) && FieldBox(e.Source) is (TextBox box, ConfigFieldViewModel field))
        {
            _ = field.TryOpenPicker(box.Text ?? string.Empty, box.CaretIndex);
        }
    }

    private static void OnFieldTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (FieldBox(e.Source) is (TextBox box, ConfigFieldViewModel field) && field.Picker.IsOpen)
        {
            field.Picker.Track(box.Text ?? string.Empty);
        }
    }

    // Up, Down, Enter and Esc go to the picker while it is open on the focused field; Tab leaves the field and the picker with it.
    private static void OnPickerKey(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || FieldBox(e.Source) is not (TextBox box, ConfigFieldViewModel field) || !field.Picker.IsOpen)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down or Key.Up:
                field.Picker.Move(e.Key == Key.Down ? 1 : -1);
                e.Handled = true;
                break;
            case Key.Enter when field.Picker.Selected is not null:
                Insert(box, field);
                e.Handled = true;
                break;
            case Key.Escape:
                e.Handled = field.Picker.Close();   // only the picker: the sheet stays open
                break;
            case Key.Tab:
                _ = field.Picker.Close();
                break;
            default:
                break;
        }
    }

    // Another field took the keyboard: its neighbours' pickers close.
    private void OnFieldFocused(object? sender, FocusChangedEventArgs e)
    {
        if (DataContext is not WorkflowsPageViewModel page || (e.Source as Control)?.DataContext is not ConfigFieldViewModel focused)
        {
            return;
        }

        foreach (var other in page.Editor.Fields.Where(f => !ReferenceEquals(f, focused) && f.Picker.IsOpen))
        {
            _ = other.Picker.Close();
        }
    }

    private static void Insert(TextBox box, ConfigFieldViewModel field)
    {
        if (field.Picker.Complete(box.Text ?? string.Empty, box.CaretIndex) is not { } edit)
        {
            return;
        }

        field.Text = edit.Text;
        box.CaretIndex = edit.Caret;
    }

#pragma warning disable CA1822, MA0041 // why: an AXAML event handler is an instance method of the view
    private void OnPickRow(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: FieldPickerRowViewModel row } control || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var template = control.GetVisualAncestors().OfType<StackPanel>().LastOrDefault(static p => p.DataContext is ConfigFieldViewModel);   // the field's own template root
        var field = template?.DataContext as ConfigFieldViewModel;
        var box = template?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.IsEffectivelyVisible && ReferenceEquals(t.DataContext, field));
        if (field is null || box is null)
        {
            return;
        }

        field.Picker.Choose(row);
        Insert(box, field);
        _ = box.Focus(NavigationMethod.Pointer);
        e.Handled = true;
    }
#pragma warning restore CA1822, MA0041

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            var field = (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control)?.DataContext as ConfigFieldViewModel;
            await page.Save(CancellationToken.None).ConfigureAwait(true);
            if (field is not null)
            {
                FocusField(field.Name);   // the form is built again from the saved revision: focus goes back to the field it was on (#3303)
            }
        }
    }

    private void FocusField(string name) =>
        Dispatcher.UIThread.Post(
            () => _ = this.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c is TextBox or CheckBox or ComboBox && c.DataContext is ConfigFieldViewModel f && string.Equals(f.Name, name, StringComparison.Ordinal) && c.Focusable && c.IsEffectivelyVisible)?.Focus(NavigationMethod.Tab),
            DispatcherPriority.Loaded);

    private async void OnReload(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.ReloadEditor(CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Escape closes the sheet; handled here, in the page, so the shell's own Escape (it closes the shell sheet) never sees it
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && DataContext is WorkflowsPageViewModel { AsksSaveFirst: true } asking)
        {
            asking.KeepEditing();   // Escape answers the question with Keep editing
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && DataContext is WorkflowsPageViewModel { IsSettingsOpen: true } open)
        {
            open.RequestCloseSheet();   // Escape asks like Done when a field changed (#3655)
            if (!open.AsksSaveFirst)
            {
                this.FindAncestorOfType<WorkflowsPage>()?.FocusEdit();
            }

            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnAskSave(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.SaveAndLeave(CancellationToken.None).ConfigureAwait(true);
            this.FindAncestorOfType<WorkflowsPage>()?.FocusEdit();
        }
    }
#pragma warning restore MA0155

    private void OnAskDiscard(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            page.DiscardAndLeave();
            this.FindAncestorOfType<WorkflowsPage>()?.FocusEdit();
        }
    }

    private void OnAskKeep(object? sender, RoutedEventArgs e) => (DataContext as WorkflowsPageViewModel)?.KeepEditing();

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void Close()
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            page.CloseSettings();
            this.FindAncestorOfType<WorkflowsPage>()?.FocusEdit();
        }
    }
}
#pragma warning restore MA0182
