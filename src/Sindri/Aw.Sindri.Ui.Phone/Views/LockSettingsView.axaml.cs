using Avalonia.Controls;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml places it in a data template, which the analyzer cannot see
/// <summary>When the app locks. It binds, and keeps the reason of a refused change in view.</summary>
internal sealed partial class LockSettingsView : UserControl
#pragma warning restore MA0182
{
    public LockSettingsView()
    {
        InitializeComponent();
        Why.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty && Why.Text is not null)
            {
                // why: at large text it stands below the fold, and it has its place only after the next layout
                Dispatcher.UIThread.Post(Why.BringIntoView, DispatcherPriority.Background);
            }
        };
    }
}
