using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml places it in a data template, which the analyzer cannot see
/// <summary>The computer form. It binds and holds no logic but where the cursor starts: in the password when that is all that is missing, else nowhere.</summary>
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
        AskForPassword();
    }

    /// <summary>Puts the keyboard up for the password, when the form is the one that only asks for it.</summary>
    internal void AskForPassword()
    {
        // why: on the Duo a keyboard that opens by itself hides the form's main button, with nothing that shows there is one
        if (DataContext is ComputerFormViewModel { Mode: FormMode.Password })
        {
            Dispatcher.UIThread.Post(() => PasswordBox.Focus(NavigationMethod.Unspecified), DispatcherPriority.Loaded);
        }
    }
}
