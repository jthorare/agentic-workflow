using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: only XAML places it, which the analyzer cannot see
/// <summary>A card that scrolls itself into view when it comes onto a page that is up.</summary>
internal sealed class RevealCard : Border
#pragma warning restore MA0182
{
    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(Border);

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible)
        {
            // why: it has its place only after the next layout
            Dispatcher.UIThread.Post(this.BringIntoView, DispatcherPriority.Background);
        }
    }
}
