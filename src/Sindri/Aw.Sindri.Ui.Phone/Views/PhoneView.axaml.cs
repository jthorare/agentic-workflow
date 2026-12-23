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

    /// <summary>How much of the bottom edge the keyboard covers.</summary>
    /// <param name="state">Whether it is up.</param>
    /// <param name="occluded">Where the phone says it is. iOS gives its size also as it goes away, so the size alone says nothing.</param>
    /// <returns>The height, or 0.</returns>
    internal static double Covered(InputPaneState? state, Rect occluded) => state == InputPaneState.Open ? occluded.Height : 0;

    /// <summary>Keeps the screen clear of the phone's edges and its keyboard.</summary>
    /// <param name="edges">The phone's safe area.</param>
    /// <param name="keyboard">The height the keyboard covers.</param>
    // The keyboard covers the bottom edge, so the larger of the two counts, never their sum.
    internal void Fit(Thickness edges, double keyboard) =>
        Slot.Margin = new Thickness(edges.Left, edges.Top, edges.Right, Math.Max(edges.Bottom, keyboard));

    private void Fit() => Fit(_insets?.SafeAreaPadding ?? default, Covered(_keyboard?.State, _keyboard?.OccludedRect ?? default));
}
