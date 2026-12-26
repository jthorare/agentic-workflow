using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the phone's styles set it, which the analyzer cannot see

/// <summary>
/// Keeps the cursor of a text box in view when the box gets another width, as when the phone folds or opens: the text wraps anew, and the box would
/// stay scrolled where it was. A change of height alone, as a keyboard makes, moves nothing, so what a person scrolled to by hand stays.
/// </summary>
internal static class CaretInView
#pragma warning restore MA0182
{
    /// <summary>Whether a box keeps its cursor in view; the phone's style for text boxes sets it.</summary>
    public static readonly AttachedProperty<bool> OnFoldProperty = AvaloniaProperty.RegisterAttached<TextBox, bool>("OnFold", typeof(CaretInView));

    static CaretInView()
    {
        _ = OnFoldProperty.Changed.AddClassHandler<TextBox>(static (box, e) =>
        {
            box.SizeChanged -= OnSize;
            if (e.GetNewValue<bool>())
            {
                box.SizeChanged += OnSize;
            }
        });
    }

    /// <summary>Gets whether a box keeps its cursor in view.</summary>
    /// <param name="box">The box.</param>
    /// <returns>Whether it does.</returns>
    public static bool GetOnFold(TextBox box) => box.GetValue(OnFoldProperty);

    /// <summary>Sets whether a box keeps its cursor in view.</summary>
    /// <param name="box">The box.</param>
    /// <param name="value">Whether it does.</param>
    public static void SetOnFold(TextBox box, bool value) => box.SetValue(OnFoldProperty, value);

    private static void OnSize(object? sender, SizeChangedEventArgs e)
    {
        if (sender is TextBox box && e.WidthChanged && e.PreviousSize.Width > 0)
        {
            // why: the box scrolls to its new place only after this layout pass
            Dispatcher.UIThread.Post(() => Show(box), DispatcherPriority.Loaded);
        }
    }

    // why: the box's own scroll viewer alone is moved; BringIntoView would scroll the page around it too
    private static void Show(TextBox box)
    {
        if (box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is { } text
            && text.FindAncestorOfType<ScrollViewer>() is { } scroll
            && text.TextLayout.HitTestTextPosition(box.CaretIndex) is var caret
            && text.TranslatePoint(caret.TopLeft, scroll) is { Y: var top })
        {
            var by = top < 0 ? top : Math.Max(0, top + caret.Height - scroll.Viewport.Height);
            scroll.Offset = new Vector(scroll.Offset.X, scroll.Offset.Y + by);
        }
    }
}
