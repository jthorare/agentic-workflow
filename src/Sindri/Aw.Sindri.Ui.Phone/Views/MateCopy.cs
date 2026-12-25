using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Mate;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// A finger that copies from the chat: a double tap or a long press on a word selects it and shows Copy above it. Elsewhere on a message a long press
/// offers the whole message. A finger that scrolls selects nothing.
/// </summary>
internal sealed class MateCopy
{
    // the menu stands this far over what it belongs to, so that the finger that lifts is not on it
    private const double Gap = 8;

    private readonly Control _chat;
    private readonly MenuFlyout _menu;
    private IPointer? _finger;
    private SelectableTextBlock? _words;
    private Rect _spot;

    private MateCopy(Control chat, MenuFlyout menu, MenuItem copy)
    {
        (_chat, _menu) = (chat, menu);
        menu.CustomPopupPlacementCallback = Place;
        copy.Click += (_, _) => _ = Copy();

        SelectableTextBlock? touched = null;
        chat.AddHandler(InputElement.PointerPressedEvent, (_, e) => (_finger, touched) = (e.Pointer, e.Source as SelectableTextBlock), RoutingStrategies.Tunnel);
        chat.AddHandler(InputElement.HoldingEvent, OnHold);
        chat.AddHandler(InputElement.DoubleTappedEvent, OnDoubleTap);

        // why: a finger that lands on words starts a selection before it has moved far enough to scroll
        chat.AddHandler(
            InputElement.ScrollGestureEvent,
            (_, _) =>
            {
                touched?.ClearSelection();
                _menu.Hide();
            },
            handledEventsToo: true);
    }

    /// <summary>Gives the chat its copying: the menu is its resource of that name.</summary>
    /// <param name="chat">The chat's view.</param>
    internal static void Attach(Control chat)
    {
        if (chat.Resources["Mate.Copy"] is MenuFlyout { Items: [MenuItem copy] } menu)
        {
            _ = new MateCopy(chat, menu, copy);
        }
    }

    private void OnHold(object? sender, HoldingRoutedEventArgs e)
    {
        if (e.HoldingState == HoldingState.Started && e.Source is Visual source && Message(source) is { } words
            && source.TranslatePoint(e.Position, words) is { } at)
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

    private void Offer(SelectableTextBlock words, Point at, bool onWords)
    {
        // why: what the finger holds must not change when it stirs
        _finger?.Capture(control: null);
        _menu.Hide();
        _words = words;
        _spot = new Rect(at.X, at.Y - (2 * Gap), 0, 0);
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

        // why: the text keeps its selection only while its own menu has the focus
        words.ContextFlyout = _menu;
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

    private static bool IsOfWord(char c) => char.IsLetterOrDigit(c) || c is '_' or '\'' or '’';

    // why: above what was touched, inside the chat's width; the phone's own column is at its side
    private void Place(CustomPopupPlacement popup)
    {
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
        if (_words is { DataContext: MateBubble bubble } words && TopLevel.GetTopLevel(words)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(words.SelectedText is { Length: > 0 } selected ? selected : bubble.Text).ConfigureAwait(true);
        }
    }
}
