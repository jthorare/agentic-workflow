using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// A finger that copies from the chat: a double tap or a long press on a word selects it and shows Copy above it. Elsewhere on a message a long press
/// offers the whole message, and on a link its address. A finger that scrolls selects nothing.
/// </summary>
internal sealed class ChatCopy
{
    // the menu stands this far over what it belongs to, so that the finger that lifts is not on it
    private const double Gap = 8;

    private readonly Control _chat;
    private readonly MenuFlyout _menu;
    private IPointer? _finger;
    private IPointer? _quiet;
    private SelectableTextBlock? _touched;
    private Control? _target;   // the words or the link that Copy is about
    private Rect _spot;
    private Point? _placedAt;
    private bool _moving;

    private ChatCopy(Control chat, MenuFlyout menu, MenuItem copy)
    {
        (_chat, _menu) = (chat, menu);
        menu.CustomPopupPlacementCallback = Place;
        copy.Click += (_, _) => _ = Copy();
        menu.Closed += (_, _) =>
        {
            if (!_moving)
            {
                (_target as SelectableTextBlock)?.ClearSelection();
            }
        };

        // why: a popup follows only its target's own bounds, and a message moves in the chat without them changing
        chat.LayoutUpdated += (_, _) => Follow();

        chat.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);

        // why: a finger takes the focus where it lifts. On words that closes the keyboard and scrolls them into view, so the lift is nobody's
        chat.AddHandler(InputElement.PointerReleasedEvent, (_, e) => e.Handled |= e.Pointer == _quiet, RoutingStrategies.Tunnel);
        chat.AddHandler(InputElement.HoldingEvent, OnHold);
        chat.AddHandler(InputElement.DoubleTappedEvent, OnDoubleTap);

        PutOutOnScroll();
        PutOutElsewhere();
    }

    // why: a finger that lands on words starts a selection before it has moved far enough to scroll
    private void PutOutOnScroll() => _chat.AddHandler(
        InputElement.ScrollGestureEvent,
        (_, _) =>
        {
            Unlight();
            _menu.Hide();
        },
        handledEventsToo: true);

    // why: the words never have the focus, so nothing else puts their highlight out on a press beside the chat
    private void PutOutElsewhere()
    {
        TopLevel? window = null;
        void Press(object? sender, PointerPressedEventArgs e) => Unlight();
        _chat.AttachedToVisualTree += (_, _) =>
        {
            window = TopLevel.GetTopLevel(_chat);
            window?.AddHandler(InputElement.PointerPressedEvent, Press, RoutingStrategies.Tunnel);
        };
        _chat.DetachedFromVisualTree += (_, _) => window?.RemoveHandler(InputElement.PointerPressedEvent, Press);
    }

    /// <summary>Gives the chat its copying: the menu is its resource of that name.</summary>
    /// <param name="chat">The chat's view.</param>
    internal static void Attach(Control chat)
    {
        if (chat.Resources["Chat.Copy"] is MenuFlyout { Items: [MenuItem copy] } menu)
        {
            _ = new ChatCopy(chat, menu, copy);
        }
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        _finger = e.Pointer;
        _touched = e.Source as SelectableTextBlock;
        _quiet = _touched is null ? null : e.Pointer;
    }

    private void Unlight()
    {
        _touched?.ClearSelection();
        (_target as SelectableTextBlock)?.ClearSelection();
    }

    private void OnHold(object? sender, HoldingRoutedEventArgs e)
    {
        if (e.HoldingState != HoldingState.Started || e.Source is not Visual source)
        {
            return;
        }

        if (source.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault(static b => b.DataContext is CardLink) is { } link)
        {
            e.Handled = true;
            OfferLink(link);
        }
        else if (Message(source) is { } words && source.TranslatePoint(e.Position, words) is { } at)
        {
            // why: handled, so that the text's own menu does not open too
            e.Handled = true;
            Offer(words, at, ReferenceEquals(source, words));
        }
    }

    private void OnDoubleTap(object? sender, TappedEventArgs e)
    {
        if (e.Source is SelectableTextBlock source && Message(source) is { } words && ReferenceEquals(source, words))
        {
            Offer(words, e.GetPosition(words), onWords: true);
        }
    }

    // The words of the message that was touched; null off a message, and on one of its buttons.
    private static SelectableTextBlock? Message(Visual source) =>
        source.GetSelfAndVisualAncestors().TakeWhile(static v => v is not Button).OfType<StackPanel>().FirstOrDefault(static p => p.Classes.Contains("message")) is { } message
            ? message.GetVisualDescendants().OfType<SelectableTextBlock>().FirstOrDefault()
            : null;

    // why: what the finger holds must not change when it stirs, and its lift is nobody's, so that a held link does not open
    private void Take(Control target)
    {
        _finger?.Capture(control: null);
        _quiet = _finger;
        _menu.Hide();
        _target = target;
    }

    private void OfferLink(Button link)
    {
        Take(link);
        _spot = new Rect(link.Bounds.Size);
        _menu.ShowAt(link);
    }

    private void Offer(SelectableTextBlock words, Point at, bool onWords)
    {
        Take(words);
        // why: as high as a finger, so that a menu flipped below it does not open under it
        _spot = new Rect(at.X, at.Y - (2 * Gap), 0, 4 * Gap);
        var origin = new Point(words.Padding.Left, words.Padding.Top);
        if (onWords && WordAt(words, at - origin) is var (start, end))
        {
            (words.SelectionStart, words.SelectionEnd) = (start, end);
            _spot = words.TextLayout.HitTestTextRange(start, end - start).First().Translate(origin).Inflate(new Thickness(0, Gap));
        }
        else
        {
            words.ClearSelection();
        }

        _menu.ShowAt(words);
    }

    private static (int Start, int End)? WordAt(SelectableTextBlock words, Point at)
    {
        var text = words.Text ?? string.Empty;
        var index = words.TextLayout.HitTestPoint(at).CharacterHit.FirstCharacterIndex;

        // why: the hit is the nearest character, and IsInside says no on some lines that the point is on, so the character's own box decides
        if (index >= text.Length || char.IsWhiteSpace(text[index]) || !words.TextLayout.HitTestTextRange(index, 1).Any(box => box.Contains(at)))
        {
            return null;
        }

        var kind = IsOfWord(text[index]);
        bool Same(char c) => !char.IsWhiteSpace(c) && IsOfWord(c) == kind;
        var (start, end) = (index, index + 1);
        while (start > 0 && Same(text[start - 1]))
        {
            start--;
        }

        while (end < text.Length && Same(text[end]))
        {
            end++;
        }

        return (start, end);
    }

    // why: a combining mark is part of its letter's word, as in Hindi, Thai or a decomposed accent
    private static bool IsOfWord(char c) => char.IsLetterOrDigit(c) || c is '_' or '\'' or '’'
        || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    private static Point? Where(Visual words) => TopLevel.GetTopLevel(words) is { } window ? words.TranslatePoint(default, window) : null;

    private void Follow()
    {
        if (!_moving && _menu.IsOpen && _target is { } target && Where(target) is { } now && _placedAt is { } then && now != then)
        {
            _placedAt = now;
            Dispatcher.UIThread.Post(MoveMenu);
        }
    }

    // why: an open flyout can't be placed again, so it is shown again; words or a link that left the chat lose it
    private void MoveMenu()
    {
        if (!_menu.IsOpen || _target is not { } target)
        {
            return;
        }

        _moving = true;
        _menu.Hide();
        _moving = false;
        if (target.FindAncestorOfType<ScrollViewer>() is { } scroll && target.TranslatePoint(_spot.Center, scroll) is { } middle
            && middle.Y >= 0 && middle.Y <= scroll.Bounds.Height)
        {
            _menu.ShowAt(target);
        }
        else
        {
            (target as SelectableTextBlock)?.ClearSelection();
        }
    }

    // why: above what was touched, inside the chat's width; the phone's own column is at its side
    private void Place(CustomPopupPlacement popup)
    {
        _placedAt = Where(popup.Target);

        // why: the anchor is in the window's coordinates, not the target's
        if (TopLevel.GetTopLevel(popup.Target) is not { } window || popup.Target.TranslatePoint(_spot.Position, window) is not { } top
            || _chat.TranslatePoint(default, window) is not { } left)
        {
            return;
        }

        var (center, half) = (top.X + (_spot.Width / 2), popup.PopupSize.Width / 2);
        if (_chat.Bounds.Width >= popup.PopupSize.Width)
        {
            center = Math.Clamp(center, left.X + half, left.X + _chat.Bounds.Width - half);
        }

        popup.AnchorRectangle = new Rect(center, top.Y, 0, _spot.Height);
        popup.Anchor = PopupAnchor.Top;
        popup.Gravity = PopupGravity.Top;
        popup.ConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipY | PopupPositionerConstraintAdjustment.SlideX | PopupPositionerConstraintAdjustment.SlideY;
    }

    private async Task Copy()
    {
        var text = _target switch
        {
            SelectableTextBlock { DataContext: ChatBubble bubble } words => words.SelectedText is { Length: > 0 } selected ? selected : bubble.Text,
            Button { DataContext: CardLink link } => link.Address.AbsoluteUri,
            _ => null,
        };
        if (text is not null && TopLevel.GetTopLevel(_target)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text).ConfigureAwait(true);
        }
    }
}
