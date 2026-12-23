using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The app's one view: the screen that shows, kept clear of the phone's edges and of its keyboard.</summary>
internal sealed partial class PhoneView : UserControl
{
    private IInsetsManager? _insets;
    private IInputPane? _keyboard;

    public PhoneView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        (_insets, _keyboard) = (TopLevel.GetTopLevel(this)?.InsetsManager, TopLevel.GetTopLevel(this)?.InputPane);
        _insets?.SafeAreaChanged += OnEdges;
        _keyboard?.StateChanged += OnKeyboard;
        Fit();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _insets?.SafeAreaChanged -= OnEdges;
        _keyboard?.StateChanged -= OnKeyboard;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnEdges(object? sender, SafeAreaChangedArgs e) => Fit();

    private void OnKeyboard(object? sender, InputPaneStateEventArgs e) => Fit();

    // The keyboard covers the bottom edge, so the larger of the two counts, never their sum.
    private void Fit()
    {
        var edges = _insets?.SafeAreaPadding ?? default;
        Slot.Margin = new Thickness(edges.Left, edges.Top, edges.Right, Math.Max(edges.Bottom, _keyboard?.OccludedRect.Height ?? 0));
    }
}
