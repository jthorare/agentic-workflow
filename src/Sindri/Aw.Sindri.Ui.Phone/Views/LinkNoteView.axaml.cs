using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: only CardView.axaml and ChatView.axaml name it, which the analyzer cannot see
/// <summary>Why a link didn't open, with a button that copies it. It scrolls into view when it says something.</summary>
internal sealed partial class LinkNoteView : StackPanel
#pragma warning restore MA0182
{
    public LinkNoteView()
    {
        InitializeComponent();
        Why.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty && Why.Text is not null && DataContext is LinkNote note && note.TakeUnseen())
            {
                // why: a link at the foot of the screen would leave the reason and its button below it
                Dispatcher.UIThread.Post(this.BringIntoView, DispatcherPriority.Background);
            }
        };
    }

    private void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LinkNote { Address: { } address } note && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            _ = Copy(clipboard, address, note);
        }
    }

    private static async Task Copy(IClipboard clipboard, Uri address, LinkNote note)
    {
        await clipboard.SetTextAsync(address.AbsoluteUri).ConfigureAwait(true);
        note.Copied();
    }
}
