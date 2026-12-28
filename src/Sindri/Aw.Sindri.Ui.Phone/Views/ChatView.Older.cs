using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Chat;

namespace Aw.Sindri.Ui.Phone.Views;

/// <content>
/// Builds the end of the chat and adds older rows near the top (issue 6039). Rows come in one job with the offset's correction, so no frame shows them out of place,
/// and a finger's scroll, which only adds to the offset, goes on.
/// </content>
internal sealed partial class ChatView
{
    private const int First = 30;
    private const int Step = 20;

    private ChatTail? _tail;
    private bool _wanting;

    /// <inheritdoc />
    public Control? ReadingRow => !_follows && _reading is { } place ? Talk.ContainerFromItem(place.Line) : null;

    // near the top from further up, or a chat that doesn't fill two screens, as short messages on the open phone
    private bool IsNearTop => (!_follows && Scroll.Offset.Y < Scroll.Viewport.Height) || Scroll.Extent.Height < 2 * Scroll.Viewport.Height;

    private void Build(ChatTalk? chat)
    {
        _tail?.Detach();
        _tail = chat is null ? null : new ChatTail(chat.Lines, () => _follows, First);
        Talk.ItemsSource = _tail;
        Want();
    }

    // why: asked from a scroll that a layout raised, where rows must not be added
    private void Want()
    {
        if (_tail is not null && !_wanting)
        {
            _wanting = true;
            Dispatcher.UIThread.Post(Older);
        }
    }

    private void Older()
    {
        _wanting = false;
        if (_chat is not { } chat || _tail is not { } tail || Scroll.Viewport.Height <= 0)
        {
            return;
        }

        CatchUp(Top());

        if (!IsNearTop)
        {
            chat.AllowOlder();
        }
        else if (tail.Hidden > 0)
        {
            _reading = Top();
            tail.Older(Step);
            UpdateLayout();
            Stay();

            // why: a few short rows may not fill the screen, and nothing else would ask again
            Want();
        }
        else
        {
            _ = chat.LoadOlder();
        }
    }

    // why: rows that a fold left in their old layout get the new one before they are seen, and the place stays as when older rows come
    private void CatchUp(Place? read)
    {
        if (Talk.ItemsPanelRoot is ChatRows { HasLate: true } rows)
        {
            var (follows, place) = (_follows, read ?? Top());
            rows.InvalidateMeasure();
            UpdateLayout();

            // why: that layout raises a scroll too, which looks like a person's when the new heights cancel out
            (_follows, _reading) = (follows, place);
            Stay();
        }
    }

    // why: at the very top a drag or a wheel moves nothing and raises no scroll, so the finger or the wheel itself asks for one more try
    private void Again()
    {
        _chat?.AllowOlder();
        Want();
    }

    private void OnOlderFound(object? sender, EventArgs e) => Want();

    // why: not through Older(), which reads only near the top, and the read may have failed after the person scrolled on
    private void OnOlderAgain(object? sender, RoutedEventArgs e)
    {
        if (_chat is { } chat)
        {
            chat.AllowOlder();
            _ = chat.LoadOlder();
        }
    }

    private void OnOlderDragged(object? sender, ScrollGestureEventArgs e)
    {
        Scroll.Offset += e.Delta;
        e.Handled = true;
    }
}
