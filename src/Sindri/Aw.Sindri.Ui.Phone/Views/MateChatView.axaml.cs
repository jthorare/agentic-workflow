using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The chat with the Mate. It follows new messages while a person is at the end, and else only says that there are some.</summary>
internal sealed partial class MateChatView : UserControl
{
    private const double Widest = 600;
    private const double Share = 0.82;

    private readonly AvaloniaLauncher _browser;
    private bool _follows = true;

    public MateChatView()
    {
        InitializeComponent();
        _browser = new AvaloniaLauncher(() => TopLevel.GetTopLevel(this));
        SizeChanged += (_, e) => Resources["Mate.BubbleWidth"] = Math.Min(Widest, e.NewSize.Width * Share);
        Scroll.ScrollChanged += OnScroll;
        Message.TextChanged += (_, _) => Flatten();
        Message.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    private bool IsAtEnd => Scroll.Offset.Y >= Scroll.Extent.Height - Scroll.Viewport.Height - 24;

    private void OnScroll(object? sender, ScrollChangedEventArgs e)
    {
        var grew = e.ExtentDelta.Y > 0;
        if (!grew && e.ExtentDelta.Y >= 0 && e.ViewportDelta.Y == 0)
        {
            _follows = IsAtEnd;
        }
        else if (_follows)
        {
            Scroll.ScrollToEnd();
        }

        if (DataContext is MateChat chat)
        {
            chat.HasNew = !_follows && !IsAtEnd && (grew || chat.HasNew);
        }
    }

    // why: the Mate's terminal takes one line, so a break shows as the space it is sent as
    private void Flatten()
    {
        var (typed, caret) = (Message.Text ?? string.Empty, Message.CaretIndex);
        if (MateChatWords.OneLine(typed) is var line && !string.Equals(line, typed, StringComparison.Ordinal))
        {
            var before = MateChatWords.OneLine(typed[..Math.Min(caret, typed.Length)]).Length;
            Message.Text = line;
            Message.CaretIndex = before;
        }
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is MateChat chat)
        {
            e.Handled = true;
            _follows = true;
            chat.Send.Execute(parameter: null);
        }
    }

    // why: whoever sends wants to see it, also from further up
    private void OnSend(object? sender, RoutedEventArgs e) => _follows = true;

    private void OnNew(object? sender, RoutedEventArgs e)
    {
        _follows = true;
        Scroll.ScrollToEnd();
    }

    private void OnLink(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CardLink link })
        {
            _ = _browser.OpenUri(link.Address, CancellationToken.None);
        }
    }
}
