using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Layout;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The app's one view: the screen that shows, kept clear of the phone's edges and of its keyboard.</summary>
internal sealed partial class PhoneView : UserControl
{
    private IInsetsManager? _insets;
    private TopLevel? _top;
    private IDisposable? _aside;
    private readonly Finger _finger;
    private readonly BoxRoom _room = new();
    private IInputPane? _keyboard;
    private bool _closed;
    private IDisposable? _away;
    private double _covered;
    private (Thickness Margin, Size Size) _laid;

    public PhoneView()
    {
        InitializeComponent();
        _finger = new Finger(Composing);
        AddHandler(BoxRow.UnderChangedEvent, (_, _) => Composing());
        AddHandler(KeyDownEvent, OnReturn);
        // why: a long press that began before the app left is still timed and would open its menu over the cover
        AddHandler(ContextRequestedEvent, (_, e) => e.Handled |= Shade.IsVisible, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, OnFocus);
        AddHandler(LostFocusEvent, OnLostFocus);
        AddHandler(LosingFocusEvent, OnLosingFocus);
        AddHandler(HoldingEvent, OnHeld, handledEventsToo: true);
        AddHandler(ScrollGestureEvent, OnScrolled, handledEventsToo: true);
        AddHandler(TappedEvent, OnTapped, handledEventsToo: true);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        // why: a lift gives the focus to what the finger is on, which for a box's own rolling text is the box
        AddHandler(PointerReleasedEvent, (_, e) => e.Handled |= CoastGuard.Lifts(e.Pointer), RoutingStrategies.Tunnel);
        // why: a box grows with its text, which pushes the button under it down behind the keyboard
        AddHandler(TextBox.TextChangedEvent, (_, _) => KeepInView());
        Cover.PropertyChanged += (_, e) =>
        {
            if (e.Property == ContentProperty)
            {
                Shut(e.NewValue is not null);
            }
        };
    }

    // why: the phone takes its picture of the app soon after it has left. The properties change here and now, not after a layout or a post, so
    // the next pass and render tick draw the cover. A hidden page loses its focus by itself, and the keyboard goes with it.
    private void Shut(bool covered)
    {
        // why: pop-ups lie beside the page, not in it, so hiding the page leaves them on the screen
        foreach (var popup in covered ? TopLevel.GetTopLevel(this)?.OpenedPopups.ToArray() ?? [] : [])
        {
            popup.Close();
        }

        Shade.IsVisible = covered;
        Slot.IsVisible = !covered;

        // why: a page that stayed built isn't attached again, so a password form is told that it is back
        if (!covered && Slot.Presenter?.Child is ComputerFormView form)
        {
            form.AskForPassword();
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        (_insets, _keyboard) = (TopLevel.GetTopLevel(this)?.InsetsManager, TopLevel.GetTopLevel(this)?.InputPane);
        _insets?.SafeAreaChanged += OnEdges;
        _keyboard?.StateChanged += OnKeyboard;
        _finger.Watch(TopLevel.GetTopLevel(this));
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(PointerPressedEvent, OnBubblePressed, RoutingStrategies.Tunnel);
        Fit();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _insets?.SafeAreaChanged -= OnEdges;
        _keyboard?.StateChanged -= OnKeyboard;
        _finger.Stop();
        _top?.RemoveHandler(PointerPressedEvent, OnBubblePressed);
        base.OnDetachedFromVisualTree(e);
    }

    /// <inheritdoc />
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        // why: folding the phone changes the height that the keyboard's place is measured against
        Fit();
        CloseBubble();
    }

    // why: with the keyboard already up, a box that takes the focus raises no keyboard event, and its button can be behind the keyboard. A tap
    // in the box that has the focus raises no focus event, so it moves no page.
    private void OnFocus(object? sender, RoutedEventArgs e)
    {
        Composing();
        if (e.Source is TextBox)
        {
            KeepInView();
        }
    }

    // why: iOS closes the keyboard after Return, while a one-line box keeps its focus, and a tap opens the keyboard only when the focus
    // changes. A box where Return does something (the Mate's, the terminal's) has marked the key as handled or accepts it.
    private void OnReturn(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None, Source: TextBox { AcceptsReturn: false } })
        {
            _ = TopLevel.GetTopLevel(this)?.FocusManager?.Focus(element: null);
        }
    }

    // why: a box that loses its focus keeps its selection, its handles and its Cut/Copy/Paste bubble while the bubble is open, so that the
    // bubble's buttons can take the focus. The keyboard's Done key takes it with no touch that would close the bubble, so both stayed over the
    // text.
    private void OnLosingFocus(object? sender, FocusChangingEventArgs e)
    {
        if (e is not { Source: TextBox { ContextFlyout: { } bubble } box, NewFocusedElement: not MenuItem })
        {
            return;
        }

        if (bubble.Target == box)
        {
            bubble.Hide();
        }
        else if (bubble.IsOpen)
        {
            // why: all boxes share one bubble, and a long press opens it on the next box while this one still has the focus. This box would
            // take that for its own bubble and keep its selection, so it has none until it has lost the focus.
            _aside = box.SetValue(ContextFlyoutProperty, null, BindingPriority.Animation);
        }
    }

    private void OnLostFocus(object? sender, RoutedEventArgs e)
    {
        _aside?.Dispose();
        _aside = null;
        Composing();
    }

    // why: an iPhone keyboard has no key that hides it, and the tab bar is away while it is up. As in iPhone apps, a tap beside the controls puts
    // it away. A drag that scrolls raises no tap. The controls are looked for under the finger, so that a disabled one counts too.
    private void OnTapped(object? sender, TappedEventArgs e)
    {
        // why: the source too, for a button that hid itself on this very tap, as the paste question's do
        if (CoastGuard.Stopped(e.Pointer) || !Classes.Contains("typing") || IsControl(e.Source as Visual) || this.GetVisualsAt(e.GetPosition(this)).Any(IsControl))
        {
            return;
        }

        // why: a second tap on words copies one of them, and the page must not have moved by then
        if (e.Source is SelectableTextBlock)
        {
            var wait = this.GetPlatformSettings()?.GetDoubleTapTime(e.Pointer.Type) ?? TimeSpan.FromMilliseconds(500);
            _away = DispatcherTimer.RunOnce(PutKeyboardAway, wait);
        }
        else
        {
            PutKeyboardAway();
        }
    }

    private void PutKeyboardAway()
    {
        _ = TopLevel.GetTopLevel(this)?.FocusManager?.Focus(element: null);
        _closed = true;
    }

    // why: the page moves as the keyboard goes, so the second tap of a double tap can find a button under the finger that was not there: it
    // would send a half-typed reply. That press is nobody's; the platform says how close in time and place makes it the second.
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        // why: handled, so that nothing on the way to the list lights up, clicks or takes the focus
        var nobodys = CoastGuard.Stops(e);
        if (nobodys || (_closed && e.ClickCount > 1))
        {
            e.Handled = true;
        }

        // why: a press that is made again comes by here once more, and must still find that the keyboard went
        _closed &= nobodys;
        _held = null;
        _away?.Dispose();
    }

    private static bool IsControl(Visual? visual) => visual?.GetSelfAndVisualAncestors().Any(static v => v is Button or TextBox or KeyRow) == true;   // a key row counts whole, with the gaps between its keys

    private void OnEdges(object? sender, SafeAreaChangedArgs e) => Fit();

    private void OnKeyboard(object? sender, InputPaneStateEventArgs e) => Fit();

    /// <summary>How much of the bottom edge the keyboard covers.</summary>
    /// <param name="state">Whether it is up.</param>
    /// <param name="occluded">Where the phone says it is. iOS gives its size also as it goes away, so the size alone says nothing.</param>
    /// <param name="height">The app's height. A keyboard that iOS puts below it covers nothing, though iOS calls it open.</param>
    /// <returns>The height, or 0.</returns>
    internal static double Covered(InputPaneState? state, Rect occluded, double height) => state == InputPaneState.Open ? Math.Clamp(height - occluded.Y, 0, occluded.Height) : 0;

    /// <summary>Keeps the screen clear of the phone's edges and its keyboard, with the box being typed in on the screen.</summary>
    /// <param name="edges">The phone's safe area.</param>
    /// <param name="keyboard">The height the keyboard covers.</param>
    internal void Fit(Thickness edges, double keyboard)
    {
        // The keyboard covers the bottom edge, so the larger of the two counts, never their sum.
        Slot.Margin = Cover.Margin = new Thickness(edges.Left, edges.Top, edges.Right, Math.Max(edges.Bottom, keyboard));

        // Home's banner and tab bar paint to the screen's edges, over that margin; what is on them stays inside it.
        var below = keyboard >= edges.Bottom ? 0 : edges.Bottom;
        Resources["Edge.Banner.Bleed"] = new Thickness(-edges.Left, 0, -edges.Right, 0);
        Resources["Edge.Banner.Inset"] = new Thickness(edges.Left, 0, edges.Right, 0);
        Resources["Edge.Tabs.Bleed"] = new Thickness(-edges.Left, 0, -edges.Right, -below);
        Resources["Edge.Tabs.Inset"] = new Thickness(edges.Left, 0, edges.Right, below);

        // HomeView hides its tab bar under this class, so it follows the keyboard alone and no touch.
        Classes.Set("typing", keyboard > 0);
        Composing();
        if (keyboard <= 0)
        {
            _room.Release();
        }

        var rose = keyboard > _covered;
        _covered = keyboard;

        // why: the phone reports its edges again with nothing moved, which must not pull back a page that a person scrolled by hand
        var moved = _laid != (Slot.Margin, Bounds.Size);
        _laid = (Slot.Margin, Bounds.Size);

        // A screen scrolls to a box that takes the focus, not to one the keyboard comes up over.
        if (rose && Typed() is { } typed)
        {
            // why: the next frame is drawn before anything posted runs, and would show the box behind the keyboard
            UpdateLayout();
            Show(typed);
        }

        if (moved)
        {
            KeepInView();
        }
    }

    // HomeView shows "Hide keyboard" under this class: the keyboard is up for a box marked "compose", where Return makes a new line.
    // Where Send stands under a box, as at the largest text, the keyboard leaves no room for both unless the computer's row goes too.
    private void Composing()
    {
        var box = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as TextBox;
        var composing = Classes.Contains("typing") && box?.Classes.Contains("compose") == true;
        Classes.Set("composing", composing);
        // why: the row must not come back under a finger that is tapping a button in the chat, which has just taken the focus
        // why: the row of the typed box alone. The other tabs stay built, and theirs can stand differently.
        var under = Classes.Contains("typing") && box?.FindAncestorOfType<BoxRow>()?.IsUnder == true;
        Classes.Set("cramped", under || (Classes.Contains("cramped") && _finger.IsDown));
    }

    private Control? Typed() => Classes.Contains("typing") ? TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control : null;

    // What is marked "keep" around the box, a button under it included, comes up first; the box itself has the last word.
    private void Show(Control focused)
    {
        var keep = focused.GetVisualAncestors().OfType<Control>().FirstOrDefault(static c => c.Classes.Contains("keep"));
        _room.Fit(focused, keep);
        keep?.BringIntoView();

        focused.BringIntoView();
    }

    private void KeepInView()
    {
        if (Typed() is { } focused)
        {
            // why: the screen has its new height only after the next layout
            // why: the keyboard can close before this runs, and the box would be lowered again for good
            Dispatcher.UIThread.Post(
                () =>
                {
                    if (Classes.Contains("typing"))
                    {
                        Show(focused);
                    }
                },
                DispatcherPriority.Background);
        }
    }

    private void Fit() => Fit(_insets?.SafeAreaPadding ?? default, Covered(_keyboard?.State, _keyboard?.OccludedRect ?? default, Bounds.Height));
}
