using System.Collections.ObjectModel;
using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// View model managing isolated side-by-side Split Personas with per-partition cookie/storage state and focus selection.
/// </summary>
#pragma warning disable MA0182 // why: standalone Workshop ViewModel wired by the stage shell PR to avoid merge conflicts
internal sealed class SplitPersonasViewModel : ObservableObject
{
    private const int DefaultMaxPanes = 4;

    private readonly Dictionary<string, Dictionary<string, string>> _cookies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> _storage = new(StringComparer.Ordinal);
    private readonly int _maxPanes;

    /// <summary>Creates a Split Personas view model.</summary>
    /// <param name="maxPanes">Maximum simultaneous side-by-side personas.</param>
    public SplitPersonasViewModel(int maxPanes = DefaultMaxPanes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPanes, 1);
        _maxPanes = maxPanes;
    }

    /// <summary>Active isolated persona panes.</summary>
    public ObservableCollection<PersonaPaneRow> Panes { get; } = [];

    /// <summary>Currently focused persona identifier, or null when empty.</summary>
    public string? ActivePersonaId { get; private set => Set(ref field, value); }

    /// <summary>Validation or conflict message for the last action, or empty when valid.</summary>
    public string StatusMessage
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasError));
        }
    } = string.Empty;

    /// <summary>True when <see cref="StatusMessage"/> holds an error.</summary>
    public bool HasError => StatusMessage.Length > 0;

    /// <summary>Adds an isolated side-by-side persona enforcing unique id and unique storage key.</summary>
    /// <param name="id">Unique persona id.</param>
    /// <param name="label">Display label.</param>
    /// <param name="storageKey">Unique cookie/storage partition key.</param>
    /// <returns>True when added.</returns>
    internal bool AddPersona(string id, string label, string storageKey)
    {
        var cleanId = id?.Trim() ?? string.Empty;
        var cleanLabel = label?.Trim() ?? string.Empty;
        var cleanKey = storageKey?.Trim() ?? string.Empty;
        if (!ValidateNewPersona(cleanId, cleanLabel, cleanKey))
        {
            return false;
        }

        _cookies[cleanId] = new Dictionary<string, string>(StringComparer.Ordinal);
        _storage[cleanId] = new Dictionary<string, string>(StringComparer.Ordinal);
        var isActive = ActivePersonaId is null;
        if (isActive)
        {
            ActivePersonaId = cleanId;
        }

        Panes.Add(new PersonaPaneRow(cleanId, cleanLabel, cleanKey, 0, 0, isActive));
        StatusMessage = string.Empty;
        return true;
    }

    /// <summary>Removes one persona and wipes its isolated session without touching sibling personas.</summary>
    /// <param name="id">Persona id to remove.</param>
    /// <returns>True when removed.</returns>
    internal bool RemovePersona(string id)
    {
        var index = FindIndex(id);
        if (index < 0)
        {
            return false;
        }

        var removedId = Panes[index].Id;
        Panes.RemoveAt(index);
        _ = _cookies.Remove(removedId);
        _ = _storage.Remove(removedId);
        if (string.Equals(ActivePersonaId, removedId, StringComparison.Ordinal))
        {
            ActivePersonaId = Panes.Count > 0 ? Panes[0].Id : null;
            RefreshActiveFlags();
        }

        StatusMessage = string.Empty;
        return true;
    }

    /// <summary>Selects the focused side-by-side persona pane.</summary>
    /// <param name="id">Persona id.</param>
    /// <returns>True when selected.</returns>
    internal bool SelectPersona(string id)
    {
        if (FindIndex(id) < 0)
        {
            StatusMessage = $"Persona '{id}' does not exist.";
            return false;
        }

        ActivePersonaId = id;
        RefreshActiveFlags();
        StatusMessage = string.Empty;
        return true;
    }

    /// <summary>Writes a cookie into one persona's isolated jar.</summary>
    /// <param name="id">Persona id.</param>
    /// <param name="name">Cookie name.</param>
    /// <param name="value">Cookie value.</param>
    /// <returns>True when stored.</returns>
    internal bool SetCookie(string id, string name, string value)
    {
        if (string.IsNullOrWhiteSpace(name) || !_cookies.TryGetValue(id, out var jar))
        {
            return false;
        }

        jar[name.Trim()] = value;
        RefreshRow(id);
        return true;
    }

    /// <summary>Reads a cookie from one persona's isolated jar.</summary>
    /// <param name="id">Persona id.</param>
    /// <param name="name">Cookie name.</param>
    /// <returns>Cookie value, or null.</returns>
    internal string? GetCookie(string id, string name) =>
        !string.IsNullOrWhiteSpace(name)
        && _cookies.TryGetValue(id, out var jar)
        && jar.TryGetValue(name.Trim(), out var value)
            ? value
            : null;

    /// <summary>Writes a storage item into one persona's isolated partition.</summary>
    /// <param name="id">Persona id.</param>
    /// <param name="key">Storage key.</param>
    /// <param name="value">Storage value.</param>
    /// <returns>True when stored.</returns>
    internal bool SetStorageItem(string id, string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key) || !_storage.TryGetValue(id, out var store))
        {
            return false;
        }

        store[key.Trim()] = value;
        RefreshRow(id);
        return true;
    }

    /// <summary>Reads a storage item from one persona's isolated partition.</summary>
    /// <param name="id">Persona id.</param>
    /// <param name="key">Storage key.</param>
    /// <returns>Stored value, or null.</returns>
    internal string? GetStorageItem(string id, string key) =>
        !string.IsNullOrWhiteSpace(key)
        && _storage.TryGetValue(id, out var store)
        && store.TryGetValue(key.Trim(), out var value)
            ? value
            : null;

    /// <summary>Clears cookies and storage for one persona without affecting sibling panes.</summary>
    /// <param name="id">Persona id.</param>
    /// <returns>True when cleared.</returns>
    internal bool ClearPersonaSession(string id)
    {
        if (!_cookies.TryGetValue(id, out var jar) || !_storage.TryGetValue(id, out var store))
        {
            return false;
        }

        jar.Clear();
        store.Clear();
        RefreshRow(id);
        return true;
    }

    private bool ValidateNewPersona(string id, string label, string storageKey)
    {
        if (id.Length == 0 || label.Length == 0 || storageKey.Length == 0)
        {
            StatusMessage = "Persona id, label, and storage key are required.";
            return false;
        }

        if (Panes.Count >= _maxPanes)
        {
            StatusMessage = string.Create(CultureInfo.InvariantCulture, $"Cannot open more than {_maxPanes} split personas.");
            return false;
        }

        if (FindIndex(id) >= 0)
        {
            StatusMessage = $"Persona '{id}' is already open.";
            return false;
        }

        if (Panes.Any(p => string.Equals(p.StorageKey, storageKey, StringComparison.OrdinalIgnoreCase)))
        {
            StatusMessage = $"Storage partition '{storageKey}' is already assigned to another persona.";
            return false;
        }

        return true;
    }

    private int FindIndex(string id)
    {
        for (var i = 0; i < Panes.Count; i++)
        {
            if (string.Equals(Panes[i].Id, id, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private void RefreshRow(string id)
    {
        var index = FindIndex(id);
        if (index < 0)
        {
            return;
        }

        var row = Panes[index];
        Panes[index] = row with { CookieCount = _cookies[id].Count, StorageCount = _storage[id].Count };
    }

    private void RefreshActiveFlags()
    {
        for (var i = 0; i < Panes.Count; i++)
        {
            var isActive = string.Equals(Panes[i].Id, ActivePersonaId, StringComparison.Ordinal);
            if (Panes[i].IsActive != isActive)
            {
                Panes[i] = Panes[i] with { IsActive = isActive };
            }
        }
    }
}
#pragma warning restore MA0182
