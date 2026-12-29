using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>A card's page. It hands its links to the phone, which opens them in the browser.</summary>
internal sealed partial class CardView : UserControl
{
    private readonly AvaloniaLauncher _browser;

    // why: what a take back answers stands above its button, which goes with the reply, so the page goes to the answer
    // It is the card that was tapped, so that a card drawn again before the answer still gets it.
    private object? _tookBack;

    public CardView()
    {
        InitializeComponent();
        _browser = new AvaloniaLauncher(() => TopLevel.GetTopLevel(this));
        TalkNote.PropertyChanged += (_, e) =>
        {
            if (_tookBack is not null && ReferenceEquals(_tookBack, DataContext) && e.Property == TextBlock.TextProperty && TalkNote.Text is not null)
            {
                _tookBack = null;
                // why: the answer has its place only after the next layout. One that is in view already moves nothing.
                Dispatcher.UIThread.Post(TalkNote.BringIntoView, DispatcherPriority.Background);
            }
        };
    }

    private void OnTakeBack(object? sender, RoutedEventArgs e) => _tookBack = DataContext;

    private void OnLink(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CardLink link } && DataContext is PhoneBoardCard card)
        {
            _ = card.Link.Open(link.Address, _browser.OpenUri);
        }
    }

    // why: a failure is said under the notes, since a card with nothing else to open hides the other line
    private void OnNoteLink(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CardLink link })
        {
            _ = Open(link, NoteLinkFailed);
        }
    }

    private void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PhoneBoardCard { Talk: { Kept: { } text } talk } && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            _ = Copy(clipboard, text, talk);
        }
    }

    private static async Task Copy(IClipboard clipboard, string text, CardTalk talk)
    {
        await clipboard.SetTextAsync(text).ConfigureAwait(true);
        talk.Copied();
    }

    private async Task Open(CardLink link, TextBlock failed)
    {
        var opened = await _browser.OpenUri(link.Address, CancellationToken.None).ConfigureAwait(true);
        (failed.Text, failed.IsVisible) = ($"{CardLabels.LinkFailed} {link.Address.AbsoluteUri}", !opened);
    }
}
