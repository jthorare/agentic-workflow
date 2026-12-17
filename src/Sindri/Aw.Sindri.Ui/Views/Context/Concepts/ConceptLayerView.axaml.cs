using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Context.Concepts;

namespace Aw.Sindri.Ui.Views.Context.Concepts;

/// <summary>The concept band: one card per concept, opened by a click or Enter.</summary>
internal sealed partial class ConceptLayerView : UserControl
{
    private ConceptLayerViewModel? _watched;

    public ConceptLayerView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Watch();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Bubble);
    }

    // p on a focused row opens its pin sheet, as the hover button does (#3677).
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && e.Key == Key.P && e.KeyModifiers == KeyModifiers.None
            && e.Source is Control and not TextBox and { DataContext: ConceptTileViewModel { ShowPinThis: true } tile } && DataContext is ConceptLayerViewModel layer)
        {
            e.Handled = true;
            layer.PinThis(tile);
        }
    }

    private void Watch()
    {
        _watched?.FocusRequested -= OnFocusRequested;
        _watched = DataContext as ConceptLayerViewModel;
        _watched?.FocusRequested += OnFocusRequested;
    }

    // After the sheet closed and the cards were drawn again: the button that opened it, or the card's Edit pin that took the place of Pin this.
    // The pin slot is hidden while focus is elsewhere (it shows on pointer-over or focus-within), so a hidden pin button falls back to the row's open button; focusing that shows the slot.
    private void OnFocusRequested(object? sender, PinFocusEventArgs e) =>
        Dispatcher.UIThread.Post(() => _ = Target(e)?.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);

    private Button? Target(PinFocusEventArgs e) => e.Target switch
    {
        PinFocus.AddSeveral => this.FindControl<Button>("AddSeveralButton"),
        PinFocus.NewPin => this.FindControl<Button>("NewPinButton"),
        PinFocus.PinThis => CardButton(e.CardId, "ConceptPin.") ?? CardButton(e.CardId, "ConceptOpen."),
        PinFocus.EditPin => CardButton(e.CardId, "ConceptEditPin.") ?? CardButton(e.CardId, "ConceptOpen."),
        _ => null,
    };

    private Button? CardButton(string? cardId, string idPrefix) => this.GetVisualDescendants().OfType<Button>()
        .FirstOrDefault(b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetAutomationId(b), idPrefix + cardId, StringComparison.Ordinal)
            && b.DataContext is ConceptTileViewModel tile && string.Equals(tile.Id, cardId, StringComparison.Ordinal));

    private void OnPinThis(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ConceptTileViewModel tile } && DataContext is ConceptLayerViewModel layer)
        {
            layer.PinThis(tile);
        }
    }

    private void OnEditPin(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ConceptTileViewModel tile } && DataContext is ConceptLayerViewModel layer)
        {
            layer.EditPin(tile);
        }
    }

    private void OnAction(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ConceptTileViewModel tile } && DataContext is ConceptLayerViewModel layer)
        {
            layer.RunAction(tile);
        }
    }

    /// <summary>"Pages in no concept (N)" was pressed.</summary>
    internal event EventHandler? NoConceptRequested;

    /// <summary>Moves focus to the "Pages in no concept (N)" link (after its panel closes).</summary>
    internal void FocusNoConceptLink() => _ = NoConceptLink.Focus(NavigationMethod.Tab);

    private void OnNoConcept(object? sender, RoutedEventArgs e) => NoConceptRequested?.Invoke(this, EventArgs.Empty);

    private void OnNewPin(object? sender, RoutedEventArgs e) => (DataContext as ConceptLayerViewModel)?.NewPin();

    private void OnAddSeveral(object? sender, RoutedEventArgs e) => (DataContext as ConceptLayerViewModel)?.AddSeveral();

    private void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ConceptTileViewModel tile })
        {
            tile.Open();
        }
    }
}
