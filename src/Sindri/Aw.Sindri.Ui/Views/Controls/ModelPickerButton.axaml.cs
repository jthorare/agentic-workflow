using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.Views.Controls;

/// <summary>
/// The button that names the agent of a place and opens the list to pick another one (issue 5696). The list opens on the agent that sits there; Up and Down move, Enter picks,
/// Esc closes, and the focus goes back to the button. The view model says what is shown and does the switch, so the Mate and a workflow step can use the same button.
/// </summary>
internal sealed partial class ModelPickerButton : UserControl
{
    /// <summary>The maximum width of the button's label text.</summary>
    public static readonly StyledProperty<double> TextMaxWidthProperty = AvaloniaProperty.Register<ModelPickerButton, double>(nameof(TextMaxWidth), 130);

    /// <summary>Where the flyout opens relative to the button.</summary>
    public static readonly StyledProperty<PlacementMode> FlyoutPlacementProperty = AvaloniaProperty.Register<ModelPickerButton, PlacementMode>(nameof(FlyoutPlacement), PlacementMode.BottomEdgeAlignedRight);

    static ModelPickerButton()
    {
        _ = TextMaxWidthProperty.Changed.AddClassHandler<ModelPickerButton>(static (button, _) => button.PickerText.MaxWidth = button.TextMaxWidth);
        _ = FlyoutPlacementProperty.Changed.AddClassHandler<ModelPickerButton>(static (button, _) => button.List.Placement = button.FlyoutPlacement);
    }

    public ModelPickerButton()
    {
        InitializeComponent();
        List.Opened += (_, _) => _ = Open();
        List.Closed += (_, _) => Dispatcher.UIThread.Post(FocusButtonIfClosed, DispatcherPriority.Loaded);
        PickerList.Closed += (_, _) => List.Hide();
        PickerList.PropertyChanged += (_, e) =>
        {
            if (e.Property == ListPicker.GroupsProperty && List.IsOpen)
            {
                FocusSoon();   // new rows are new controls: the one with the focus is gone
            }
        };
        PickerList.Picked += (_, picked) =>
        {
            List.Hide();
            _ = Model?.Choose(picked.Value.Id, CancellationToken.None);
        };
        PickerBody.AddHandler(KeyDownEvent, OnBodyKeyDown, RoutingStrategies.Bubble);
        WireHide();
    }

    private PopupFlyoutBase List => (PopupFlyoutBase)PickerButton.Flyout!;   // why: the XAML declares a Flyout

    private ModelPickerViewModel? Model => DataContext as ModelPickerViewModel;

    /// <summary>Gets or sets the maximum width of the button's label text.</summary>
    internal double TextMaxWidth
    {
        get => GetValue(TextMaxWidthProperty);
        set => SetValue(TextMaxWidthProperty, value);
    }

    /// <summary>Gets or sets where the flyout opens relative to the button.</summary>
    internal PlacementMode FlyoutPlacement
    {
        get => GetValue(FlyoutPlacementProperty);
        set => SetValue(FlyoutPlacementProperty, value);
    }

    /// <summary>Whether the list is open.</summary>
    internal bool IsOpen => List.IsOpen;

    /// <summary>The button that takes the focus; the control around it takes none.</summary>
    internal Control Face => PickerButton;

    private void WireHide()
    {
        DetachedFromVisualTree += (_, _) => List.Hide();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && !IsVisible)
            {
                List.Hide();
            }
        };
        PickerButton.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsEnabledProperty && !PickerButton.IsEnabled)
            {
                List.Hide();
            }
        };
    }

    private void OnBodyKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            List.Hide();
            e.Handled = true;
        }
    }

    private void OnTryAgain(object? sender, RoutedEventArgs e) => _ = Open();

    // the rows of the last time show at once, and the read may bring new ones
    private async Task Open()
    {
        FocusSoon();
        if (Model is { } model)
        {
            await model.Load(CancellationToken.None).ConfigureAwait(true);
            if (List.IsOpen)
            {
                FocusSoon();
            }
        }
    }

    // why: the rows are drawn first
    private void FocusSoon() => Dispatcher.UIThread.Post(FocusList, DispatcherPriority.Loaded);

    private void FocusButtonIfClosed()
    {
        if (!List.IsOpen && PickerButton.IsEffectivelyVisible && PickerButton.IsEffectivelyEnabled)
        {
            _ = PickerButton.Focus(NavigationMethod.Tab);
        }
    }

    // a row that already has the focus keeps it
    private void FocusList()
    {
        if (!List.IsOpen)
        {
            return;
        }

        var rows = PickerList.GetVisualDescendants().OfType<SelectableTile>().ToList();
        if (rows.Exists(static r => r.IsFocused) || PickerTryAgain.IsFocused)
        {
            return;
        }

        var fallback = PickerTryAgain.IsEffectivelyVisible ? (Control)PickerTryAgain : PickerBody;
        var target = rows.Find(static r => r.IsSelected) ?? rows.Find(static r => !r.IsUnavailable) ?? (rows.Count > 0 ? rows[0] : fallback);
        _ = target.Focus(NavigationMethod.Tab);
    }
}
