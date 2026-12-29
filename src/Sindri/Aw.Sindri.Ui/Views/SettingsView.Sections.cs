using System.ComponentModel;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.ViewModels.Settings;

namespace Aw.Sindri.Ui.Views;

/// <summary>Settings' list of sections and its keyboard: Down from the filter reaches the list, Enter goes into the section, Esc comes back.</summary>
internal sealed partial class SettingsView
{
    private LinearConnectionViewModel? _linear;
    private INotifyPropertyChanged?[] _cards = [];
    private bool _wordsRead;

    private void WireSections()
    {
        // Tunnelled: the text box takes Down and the list box takes Enter for themselves.
        SettingsFilterBox.AddHandler(KeyDownEvent, OnFilterKey, RoutingStrategies.Tunnel);
        SettingsSections.AddHandler(KeyDownEvent, OnSectionKey, RoutingStrategies.Tunnel);
        SettingsBody.AddHandler(PointerPressedEvent, (_, _) => _settings?.Keep(), RoutingStrategies.Tunnel);
        SettingsBody.GotFocus += (_, _) => _settings?.Keep();
        AddHandler(KeyDownEvent, OnEscape);   // bubbling: a card that uses Esc itself keeps it
        _litTimer.Tick += (_, _) => Unlight();
    }

    // Connect (the issue sheet, Work's card) focuses a key box, which only a shown section can take.
    private void WatchLinearReveal()
    {
        _linear?.RevealRequested -= OnLinearReveal;
        _linear = _settings?.LinearConnection;
        _linear?.RevealRequested += OnLinearReveal;
    }

    private void OnLinearReveal(object? sender, EventArgs e) => _settings?.Open(SettingsSection.Connections);

    // A card that changed may show other words, or rows with no controls yet.
    private void WatchCards()
    {
        foreach (var card in _cards)
        {
            card?.PropertyChanged -= OnCardChanged;
        }

        _cards = _settings is { } s
            ? [s.Setup, s.ModelChoice, s.LabelChoice, s.SurfaceChoice, s.StandingInstructions, s.StandingInstructions?.General, s.Sandbox, s.Library, s.LinearConnection, s.TodoNoteCard, s.RemoteAccess, s.Banners]
            : [];
        foreach (var card in _cards)
        {
            card?.PropertyChanged += OnCardChanged;
        }

        _wordsRead = false;
    }

    private void OnCardChanged(object? sender, PropertyChangedEventArgs e) => _wordsRead = false;

    // A section that never showed has no controls to read, so a search starts by laying every one out; further letters only read.
    private void GatherShownText(SettingsViewModel settings)
    {
        if (settings.Searching)
        {
            Unlight();
        }

        if (!settings.Searching)
        {
            _wordsRead = false;
        }
        else if (_wordsRead)
        {
            CollectShownText(settings);
        }
        else
        {
            settings.Gather(() =>
            {
                UpdateLayout();
                CollectShownText(settings);
            });
            _wordsRead = true;
        }
    }

    // Down goes to the list, Enter opens the found section.
    private void OnFilterKey(object? sender, KeyEventArgs e)
    {
        if (_settings is null)
        {
            return;
        }

        if (e.Key == Key.Down && SelectedRow() is { } row)
        {
            e.Handled = row.Focus(NavigationMethod.Directional);
        }
        else if (e.Key == Key.Enter && _settings.Searching)
        {
            e.Handled = GoInto(_settings.SelectedEntry);
        }
    }

    // Esc clears the search first; without one it goes from a section back to the list.
    private void OnEscape(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || _settings is null)
        {
            return;
        }

        if (_settings.Filter.Length > 0)
        {
            _settings.Filter = string.Empty;
            e.Handled = SettingsFilterBox.Focus(NavigationMethod.Tab);
        }
        else if (SettingsBody.IsKeyboardFocusWithin && SelectedRow() is { } row)
        {
            e.Handled = row.Focus(NavigationMethod.Directional);
        }
    }

    private InputElement? SelectedRow() => SettingsSections.ContainerFromIndex(Math.Max(0, SettingsSections.SelectedIndex));

    // "Go to Library" on the todo note card.
    internal void ShowLibrary()
    {
        if (_settings is { HasLibrary: true })
        {
            _ = GoInto(SettingsSection.Library);
        }
    }

    private void OnSectionKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Right)
        {
            e.Handled = GoInto(_settings?.SelectedEntry);
        }
    }

    // A click on a found section opens it; without a filter the selection has already shown it.
    private void OnSectionTapped(object? sender, TappedEventArgs e)
    {
        if (_settings is { Searching: true, SelectedEntry: { } entry })
        {
            _ = GoInto(entry);
        }
    }

    private bool GoInto(SettingsSectionEntry? entry) => entry is not null && GoInto(entry.Section);

    // Opening a section rebuilds a filtered list, which drops the focus: it goes to the lit setting's control or the one nearest its words, else to the section's first one, or to its row when it has none.
    private bool GoInto(SettingsSection section)
    {
        if (_settings is null)
        {
            return false;
        }

        var words = TypedWords();
        _settings.Open(section);
        Dispatcher.UIThread.Post(
            () =>
            {
                Light(words);
                var target = RowControl(_lit) ?? NearControl(_lit) ?? SettingsBody.GetVisualDescendants().OfType<InputElement>().FirstOrDefault(Leads) ?? SelectedRow();
                _ = target?.Focus(NavigationMethod.Tab);
            },
            DispatcherPriority.Loaded);
        return true;
    }
}
