using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Instructions;

namespace Aw.Sindri.Ui.Views.Instructions;

/// <summary>One standing instructions text: a click calls the view model, and focus goes back to the box, since the button pressed hides or turns off.</summary>
internal sealed partial class StandingTextEditor : UserControl
{
    public StandingTextEditor()
    {
        InitializeComponent();
    }

    private StandingTextViewModel? Editor => DataContext as StandingTextViewModel;

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        _ = Editor?.Save(CancellationToken.None);
        BackToBox();
    }

    private void OnKeepMine(object? sender, RoutedEventArgs e)
    {
        _ = Editor?.KeepMine(CancellationToken.None);
        BackToBox();
    }

    private void OnUseTheirs(object? sender, RoutedEventArgs e)
    {
        Editor?.UseTheirs();
        BackToBox();
    }

    private void OnDiscard(object? sender, RoutedEventArgs e)
    {
        Editor?.Discard();
        BackToBox();
    }

    private void BackToBox() => _ = StandingText.Focus(NavigationMethod.Tab);
}
