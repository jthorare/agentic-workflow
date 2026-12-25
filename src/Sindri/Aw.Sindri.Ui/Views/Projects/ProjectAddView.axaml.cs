using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Views.Projects;

#pragma warning disable MA0182 // why: ShellView.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>The Add project sheet inside the shell's sheet: its tabs and buttons call the view model, and By hand puts focus in Name (#3240).</summary>
internal sealed partial class ProjectAddView : UserControl
{
    private ProjectAddViewModel? _watched;

    public ProjectAddView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Watch();
    }

    private ProjectAddViewModel? Sheet => DataContext as ProjectAddViewModel;

    private void Watch()
    {
        if (_watched is { } old)
        {
            old.NameFocusRequested -= OnNameFocus;
        }

        _watched = Sheet;
        if (_watched is { } now)
        {
            now.NameFocusRequested += OnNameFocus;
            if (now.IsByHand)
            {
                FocusName();
            }
        }
    }

    private void OnNameFocus(object? sender, EventArgs e) => FocusName();

    // Posted at Loaded so the By hand panel is visible and laid out before Name takes focus.
    private void FocusName() => Dispatcher.UIThread.Post(FocusNameNow, DispatcherPriority.Loaded);

    private void FocusNameNow()
    {
        if (Sheet?.IsByHand == true)
        {
            _ = ProjectAddName.Focus(NavigationMethod.Tab);
        }
    }

    // Enter in a one-line field (Name, Target) saves when Save is allowed (#3240).
    private void OnFieldKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && Sheet is { CanSave: true } sheet)
        {
            e.Handled = true;
            _ = sheet.Save(CancellationToken.None);
        }
    }

    private void OnFromLinear(object? sender, RoutedEventArgs e)
    {
        Sheet?.SelectFromLinear();
        Keep(sender);
    }

    private void OnConnect(object? sender, RoutedEventArgs e) => (DataContext as ProjectAddViewModel)?.RequestConnect();

    private void OnByHand(object? sender, RoutedEventArgs e)
    {
        Sheet?.SelectByHand();
        Keep(sender);
    }

    // A toggle flips itself on a click; the tab shown is the view model's, so a click on the tab already on leaves it on.
    private void Keep(object? sender)
    {
        if (sender is ToggleButton { Name: { } name } button)
        {
            button.IsChecked = string.Equals(name, "ProjectAddTabLinear", StringComparison.Ordinal) ? Sheet?.IsFromLinear : Sheet?.IsByHand;
        }
    }

    private void OnAttach(object? sender, RoutedEventArgs e) => ((sender as Button)?.DataContext as ProjectLinearRowViewModel)?.RequestAttach();

    private void OnSave(object? sender, RoutedEventArgs e) => _ = Sheet?.Save(CancellationToken.None);

    private void OnCancel(object? sender, RoutedEventArgs e) => Sheet?.Cancel();
}
#pragma warning restore MA0182
