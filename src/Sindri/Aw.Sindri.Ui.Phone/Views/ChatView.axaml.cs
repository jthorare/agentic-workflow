using System.Collections.Specialized;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// A chat with an agent. It follows new messages while a person is at the end. Further up, the message at the top stays there, whatever is added, taken away or folded,
/// and a button says that there are new ones.
/// </summary>
internal sealed partial class ChatView : UserControl, ChatRows.IReader
{
    private const double Widest = 600;
    private const double Share = 0.82;

    // six lines of text, and two at the least
    private const double TallestBox = 160;
    private const double LowestBox = 64;
    private const double Near = 0.5;

    private readonly AvaloniaLauncher _browser;
    private bool _follows = true;
    private ChatTalk? _chat;
    private Place? _reading;
    private double? _placed;

    public static readonly StyledProperty<IChatHost?> HostProperty = AvaloniaProperty.Register<ChatView, IChatHost?>(nameof(Host));

    public ChatView()
    {
        InitializeComponent();
        ChatCopy.Attach(this);
        _browser = new AvaloniaLauncher(() => TopLevel.GetTopLevel(this));
        SizeChanged += (_, e) => Fit(e.NewSize);
        DataContextChanged += (_, _) => Watch(DataContext as ChatTalk);
        AttachedToVisualTree += (_, _) => Watch(DataContext as ChatTalk);
        DetachedFromVisualTree += (_, _) => Watch(chat: null);
        Scroll.ScrollChanged += OnScroll;
        OlderAgain.AddHandler(ScrollGestureEvent, OnOlderDragged);
        Message.TextChanged += (_, _) => Flatten();
        Message.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        // why: handled too, since a flick may begin with the finger that stopped a roll
        Scroll.AddHandler(PointerPressedEvent, (_, _) => Again(), RoutingStrategies.Tunnel, handledEventsToo: true);
        Scroll.AddHandler(PointerWheelChangedEvent, (_, _) => Again(), RoutingStrategies.Tunnel);
    }

    /// <summary>Gets or sets the page around the chat; without one the box shows and no terminal is offered.</summary>
    public IChatHost? Host
    {
        get => GetValue(HostProperty);
        set => SetValue(HostProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        // why: before the rows are measured. Set afterwards, the rows far from the end would keep the first width
        if (double.IsFinite(availableSize.Width))
        {
            var width = Math.Min(Widest, Math.Floor(availableSize.Width * Share));
            if (!this.TryFindResource("Chat.BubbleWidth", out var now) || now is not double was || Math.Abs(was - width) > Near)
            {
                Resources["Chat.BubbleWidth"] = width;
            }
        }

        return base.MeasureOverride(availableSize);
    }

    private bool IsAtEnd => Scroll.Offset.Y >= Scroll.Extent.Height - Scroll.Viewport.Height - 24;

    // why: under a keyboard little height is left, and the box takes at most half of it, so that the reason for a refusal shows too
    private void Fit(Size room) => Message.MaxHeight = Math.Clamp(room.Height / 2, LowestBox, TallestBox);

    // why: the chat outlives this view, so the view lets go of it when it leaves the screen
    private void Watch(ChatTalk? chat)
    {
        _chat?.Lines.CollectionChanged -= OnLines;
        _chat?.OlderFound -= OnOlderFound;
        _chat?.Heard -= OnHeard;
        _chat = chat;
        Build(chat);
        _chat?.Lines.CollectionChanged += OnLines;
        _chat?.OlderFound += OnOlderFound;
        _chat?.Heard += OnHeard;
    }

    // why: the new lines are not laid out yet, so "at the end" is about the place before them, as in OnLines
    private void OnHeard(object? sender, EventArgs e)
    {
        if (sender is not ChatTalk chat || !IsEffectivelyVisible)
        {
            return;
        }

        string words;
        try
        {
            words = ChatNews.Words(chat.Subject.Name, chat.News, _follows || IsAtEnd);
        }
        catch (RegexMatchTimeoutException)
        {
            return;   // why: this runs inside the chat's read, and a fault here would stop all later reads
        }

        chat.Announce?.Invoke(words);
    }

    private void OnLines(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // why: a line at the top is an older one, and more of them may be wanted
        if (e is { Action: NotifyCollectionChangedAction.Add, NewStartingIndex: 0 })
        {
            Want();
        }

        if (e is { Action: NotifyCollectionChangedAction.Add, NewStartingIndex: > 0 } && !_follows)
        {
            // why: the new line isn't laid out yet, so this is about the place before it
            _follows = IsAtEnd;
            _chat?.HasNew = !_follows;
        }
    }

    private void OnScroll(object? sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentDelta != default || e.ViewportDelta != default)
        {
            Stay();
        }
        else if (_placed is not { } own || Math.Abs(Scroll.Offset.Y - own) > Near)
        {
            // a person moved it
            (_follows, _reading, _placed) = (IsAtEnd, Top(), null);
        }

        if (IsAtEnd)
        {
            _chat?.HasNew = false;
        }

        CatchUp(_reading);
        Want();
    }

    private void Stay()
    {
        if (_follows)
        {
            Scroll.ScrollToEnd();
        }
        else if (_reading is { } place && Talk.ContainerFromItem(place.Line) is { } line)
        {
            Keep(Talk.Bounds.Y + line.Bounds.Y + (place.Share * line.Bounds.Height));
        }
        else
        {
            _reading = Top();   // why: the message being read is gone, so the one that is there now stays
        }
    }

    private void Keep(double top)
    {
        if (Math.Abs(top - Scroll.Offset.Y) > Near)
        {
            Scroll.Offset = new Vector(Scroll.Offset.X, top);
            _placed = Scroll.Offset.Y;
        }
    }

    // The line at the top edge, and how much of it is above the edge.
    private Place? Top()
    {
        var edge = Scroll.Offset.Y - Talk.Bounds.Y;
        return Talk.GetRealizedContainers().FirstOrDefault(c => c.Bounds.Bottom > edge) is { Bounds.Height: > 0 } line && Talk.ItemFromContainer(line) is { } item
            ? new Place(item, (edge - line.Bounds.Y) / line.Bounds.Height)
            : null;
    }

    // why: the terminal takes one line, so a break shows as the space it is sent as
    private void Flatten()
    {
        var (typed, caret) = (Message.Text ?? string.Empty, Message.CaretIndex);
        if (ChatWords.OneLine(typed) is var line && !string.Equals(line, typed, StringComparison.Ordinal))
        {
            var before = ChatWords.OneLine(typed[..Math.Min(caret, typed.Length)]).Length;
            Message.Text = line;
            Message.CaretIndex = before;
        }
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is ChatTalk chat)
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

    // why: the rest opens below what is being read, so the page must not move, not even to follow the end
    private void OnShowAll(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ChatBubble bubble })
        {
            (_follows, _reading) = (false, null);
            bubble.ShowAll.Execute(parameter: null);
            UpdateLayout();
            _reading = Top();
        }
    }

    private void OnLink(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CardLink link } button && button.GetVisualAncestors().OfType<Control>().Select(static c => c.DataContext).OfType<ChatBubble>().FirstOrDefault() is { } bubble)
        {
            _ = Open(bubble, link.Address);
        }
    }

    // why: the note makes its message higher, so a reader further up keeps the place as it is now, not as a share of the old height
    private async Task Open(ChatBubble bubble, Uri address)
    {
        await bubble.Link.Open(address, _browser.OpenUri).ConfigureAwait(true);
        if (!_follows)
        {
            _reading = null;
            UpdateLayout();
            _reading = Top();
        }
    }

    private sealed record Place(object Line, double Share);
}
