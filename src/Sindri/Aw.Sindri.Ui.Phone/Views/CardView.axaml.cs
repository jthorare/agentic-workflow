using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>A card's page. It hands its links to the phone, which opens them in the browser.</summary>
internal sealed partial class CardView : UserControl
{
    private readonly AvaloniaLauncher _browser;

    public CardView()
    {
        InitializeComponent();
        _browser = new AvaloniaLauncher(() => TopLevel.GetTopLevel(this));
    }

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
