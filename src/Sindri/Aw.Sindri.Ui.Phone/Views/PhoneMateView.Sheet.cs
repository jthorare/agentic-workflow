using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <content>Puts the Mate's sheet over the tabs, and the chips in their row.</content>
internal sealed partial class PhoneMateView
{
    private MateOrchestratorViewModel? _sheet;
    private HomeViewModel? _home;
    private bool _leaving;

    /// <summary>Gets what a screen reader says of a picked row.</summary>
    public static FuncValueConverter<bool, string> Picked { get; } = new(static on => on ? "Selected" : string.Empty);

    private ModalSheetHost? Host => this.FindAncestorOfType<HomeView>()?.Overflow;

    private void Serve(MateTab? tab)
    {
        if (!this.IsAttachedToVisualTree())
        {
            tab = null;
        }

        if (ReferenceEquals(_sheet, tab?.Orchestrator))
        {
            return;
        }

        _sheet?.PropertyChanged -= OnSheet;
        Follow(home: null);
        _sheet = tab?.Orchestrator;
        _sheet?.PropertyChanged += OnSheet;
        _chat.Chips.Content = tab is null ? null : Row(tab.Chips);

        // why: the row above this page, with the button that opens the sheet, isn't there yet
        Dispatcher.UIThread.Post(Present, DispatcherPriority.Loaded);
    }

    private static KeyRow Row(IReadOnlyList<PhoneChoice> chips)
    {
        var row = new KeyRow();
        foreach (var chip in chips)
        {
            var key = new Button { Content = chip.Label, Command = chip.Open, Margin = new Avalonia.Thickness(1, 0) };
            key.Classes.AddRange(["phone", "small", "chip"]);
            row.Keys.Add(key);
        }

        return row;
    }

    private void OnSheet(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(MateOrchestratorViewModel.Page), StringComparison.Ordinal))
        {
            Present();
        }
    }

    private void Present()
    {
        if (_sheet is not { } sheet || Host is not { } host)
        {
            return;
        }

        if (sheet.Page == MatePage.None)
        {
            // why: a tap on Close is already taking it off
            if (!_leaving && _home is not null)
            {
                host.Dismiss();
            }

            Follow(home: null);
            return;
        }

        Follow(this.FindAncestorOfType<HomeView>()?.DataContext as HomeViewModel);
        host.Present((Control?)Trigger() ?? this, sheet.Title, Page(sheet), Leave, Trigger);
    }

    private static UserControl Page(MateOrchestratorViewModel sheet)
    {
        UserControl page = sheet.Page switch
        {
            MatePage.Model => new MateModelPickerSheet(),
            MatePage.Instructions => new StandingInstructionsSheet(),
            MatePage.Asks => new MateAsksSheet(),
            MatePage.None or MatePage.Menu or _ => new MateOrchestratorSheet(),
        };
        page.DataContext = sheet;
        return page;
    }

    private bool Leave()
    {
        _leaving = true;
        try
        {
            return _sheet?.Leave(MatePage.None) != false;
        }
        finally
        {
            _leaving = false;
        }
    }

    // The button that opens the sheet stands in the computer's row, or in the middle of an empty page.
    private Button? Trigger() => this.FindAncestorOfType<HomeView>()?.GetVisualDescendants().OfType<MateButtonsView>()
        .Select(static v => v.Sheet).FirstOrDefault(static b => b.IsEffectivelyVisible);

    private void Follow(HomeViewModel? home)
    {
        if (!ReferenceEquals(_home, home))
        {
            _home?.PropertyChanged -= OnHome;
            _home = home;
            _home?.PropertyChanged += OnHome;
        }
    }

    // why: a tapped notification can bring another tab up under the sheet
    private void OnHome(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(HomeViewModel.Tab), StringComparison.Ordinal))
        {
            _sheet?.Hide();
        }
    }
}
