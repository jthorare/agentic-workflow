using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml places it in a data template, which the analyzer cannot see
/// <summary>The computer form. It binds and holds no logic but where the cursor starts: in the password when that is all that is missing.</summary>
internal sealed partial class ComputerFormView : UserControl
#pragma warning restore MA0182
{
    public ComputerFormView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var first = DataContext is ComputerFormViewModel { Mode: FormMode.Password } ? PasswordBox : NameBox;
        Dispatcher.UIThread.Post(() => first.Focus(NavigationMethod.Unspecified), DispatcherPriority.Loaded);
    }
}
