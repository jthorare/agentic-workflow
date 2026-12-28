using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.ViewModels.Settings;

namespace Aw.Sindri.Ui.Views;

/// <summary>Settings' list of sections and its keyboard: Down from the filter reaches the list, Enter goes into the section.</summary>
internal sealed partial class SettingsView
{
    private LinearConnectionViewModel? _linear;

    private void WireSections()
    {
        // Tunnelled: the text box takes Down and the list box takes Enter for themselves.
        SettingsFilterBox.AddHandler(KeyDownEvent, OnFilterKey, RoutingStrategies.Tunnel);
        SettingsSections.AddHandler(KeyDownEvent, OnSectionKey, RoutingStrategies.Tunnel);
        SettingsBody.AddHandler(PointerPressedEvent, (_, _) => _settings?.Keep(), RoutingStrategies.Tunnel);
        SettingsBody.GotFocus += (_, _) => _settings?.Keep();
    }

    // Connect (the issue sheet, Work's card) focuses a key box, which only a shown section can take.
    private void WatchLinearReveal()
    {
        _linear?.RevealRequested -= OnLinearReveal;
        _linear = _settings?.LinearConnection;
        _linear?.RevealRequested += OnLinearReveal;
    }

    private void OnLinearReveal(object? sender, EventArgs e) => _settings?.Open(SettingsSection.Connections);

    // Every section is laid out while its words are read: one that never showed has no controls yet.
    private void GatherShownText(SettingsViewModel settings)
    {
        if (settings.Searching)
        {
            settings.Gather(() =>
            {
                UpdateLayout();
                CollectShownText(settings);
            });
        }
    }

    // Esc clears the filter, Down goes to the list, Enter opens the found section.
    private void OnFilterKey(object? sender, KeyEventArgs e)
    {
        if (_settings is null)
        {
            return;
        }

        if (e.Key == Key.Escape && _settings.Filter.Length > 0)
        {
            _settings.Filter = string.Empty;
            e.Handled = true;
        }
        else if (e.Key == Key.Down && SettingsSections.ContainerFromIndex(Math.Max(0, SettingsSections.SelectedIndex)) is { } row)
        {
            e.Handled = row.Focus(NavigationMethod.Directional);
        }
        else if (e.Key == Key.Enter && _settings.Searching)
        {
            e.Handled = GoInto(_settings.SelectedEntry);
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
            _settings.Open(entry.Section);
        }
    }

    private bool GoInto(SettingsSectionEntry? entry)
    {
        if (_settings is null || entry is null)
        {
            return false;
        }

        _settings.Open(entry.Section);
        Dispatcher.UIThread.Post(
            () => SettingsBody.GetVisualDescendants().OfType<InputElement>()
                .FirstOrDefault(static c => c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled)?
                .Focus(NavigationMethod.Tab),
            DispatcherPriority.Loaded);
        return true;
    }
}
