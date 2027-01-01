using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// Shows a control that a view model keeps, such as a terminal or its buttons, and only while this is on screen. The next view can then take it:
/// a control can stand in one place at a time, and a view that is gone keeps its bindings.
/// </summary>
internal sealed class KeptHost : ContentControl
{
    // why: for an object the XAML compiler makes a setter of its own that names this class, which ties its namespace and this one in a circle (ARCH-CYCLE-001)
    public static readonly StyledProperty<Control?> KeptProperty = AvaloniaProperty.Register<KeptHost, Control?>(nameof(Kept));

    private bool _on;

    public Control? Kept
    {
        get => GetValue(KeptProperty);
        set => SetValue(KeptProperty, value);
    }

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(ContentControl);

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _on = true;
        Content = Kept;
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _on = false;
        Content = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KeptProperty && _on)
        {
            Content = Kept;
        }
    }
}
