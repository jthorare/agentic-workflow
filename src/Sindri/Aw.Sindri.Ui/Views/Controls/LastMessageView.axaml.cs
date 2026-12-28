using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.Views.Controls;

#pragma warning disable MA0182 // why: made by the XAML compiler
/// <summary>What an ended agent said last, as plain text, with a button that reads it again after a failure.</summary>
internal sealed partial class LastMessageView : UserControl
{
    public LastMessageView()
    {
        InitializeComponent();
    }

    private void OnLoad(object? sender, RoutedEventArgs e) => _ = (DataContext as StepMessageViewModel)?.Load(CancellationToken.None);
}
#pragma warning restore MA0182
