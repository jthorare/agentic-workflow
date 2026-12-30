using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.Personas;

/// <summary>
/// Coordinates isolated side-by-side persona partitions so cookies and web storage never leak across concurrent sessions.
/// </summary>
public sealed class SplitPersonaCoordinator
{
    /// <summary>Default maximum number of simultaneous side-by-side persona panes.</summary>
    public const int DefaultMaxPersonas = 4;

    private readonly Lock _gate = new();
    private readonly List<SessionBucket> _sessions = [];
    private readonly int _maxPersonas;
    private PersonaId? _activeId;

    /// <summary>Creates a split-persona coordinator with a bounded pane cap.</summary>
    /// <param name="maxPersonas">Maximum simultaneous personas.</param>
    public SplitPersonaCoordinator(int maxPersonas = DefaultMaxPersonas)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPersonas, 1);
        _maxPersonas = maxPersonas;
    }

    /// <summary>Gets the currently focused persona identifier, or null when no personas are active.</summary>
    public PersonaId? ActivePersonaId
    {
        get
        {
            lock (_gate)
            {
                return _activeId;
            }
        }
    }

    /// <summary>Registers a new isolated persona partition, enforcing unique id and unique storage key.</summary>
    /// <param name="partition">Partition specification.</param>
    /// <returns>The created session snapshot, or an expected error.</returns>
    public Result<PersonaSessionState> AddPersona(PersonaPartition partition)
    {
        ArgumentNullException.ThrowIfNull(partition);
        if (!partition.Id.IsInitialized() || string.IsNullOrWhiteSpace(partition.Label) || string.IsNullOrWhiteSpace(partition.StorageKey))
        {
            return PersonaErrors.Invalid.With("Persona id, label, and storage key must be initialized and non-empty.");
        }

        var normalized = partition with
        {
            Label = partition.Label.Trim(),
            StorageKey = partition.StorageKey.Trim(),
            Role = (partition.Role ?? string.Empty).Trim(),
        };
        lock (_gate)
        {
            var check = ValidateAddition(normalized);
            if (check is not null)
            {
                return check;
            }

            var bucket = new SessionBucket(normalized);
            _sessions.Add(bucket);
            _activeId ??= normalized.Id;
            return Snapshot(bucket);
        }
    }

    /// <summary>Removes one persona and discards its isolated cookies and storage without touching sibling partitions.</summary>
    /// <param name="id">Persona identifier.</param>
    /// <returns>True when the persona was removed.</returns>
    public bool RemovePersona(PersonaId id)
    {
        lock (_gate)
        {
            var index = _sessions.FindIndex(s => s.Partition.Id == id);
            if (index < 0)
            {
                return false;
            }

            _sessions.RemoveAt(index);
            if (_activeId == id)
            {
                _activeId = _sessions.Count > 0 ? _sessions[0].Partition.Id : null;
            }

            return true;
        }
    }

    /// <summary>Switches the focused side-by-side persona.</summary>
    /// <param name="id">Target persona identifier.</param>
    /// <returns>The focused session snapshot, or not found.</returns>
    public Result<PersonaSessionState> SelectPersona(PersonaId id)
    {
        lock (_gate)
        {
            var bucket = FindBucket(id);
            if (bucket is null)
            {
                return PersonaErrors.NotFound.With($"Persona '{id.Value}' is not active.");
            }

            _activeId = id;
            return Snapshot(bucket);
        }
    }

    /// <summary>Writes a cookie exclusively into one persona's isolated cookie jar.</summary>
    /// <param name="id">Target persona identifier.</param>
    /// <param name="name">Cookie name.</param>
    /// <param name="value">Cookie value.</param>
    /// <returns>Updated session snapshot, or an error.</returns>
    public Result<PersonaSessionState> SetCookie(PersonaId id, string name, string value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return PersonaErrors.Invalid.With("Cookie name must be non-empty.");
        }

        lock (_gate)
        {
            var bucket = FindBucket(id);
            if (bucket is null)
            {
                return PersonaErrors.NotFound.With($"Persona '{id.Value}' is not active.");
            }

            bucket.Cookies[name.Trim()] = value;
            return Snapshot(bucket);
        }
    }

    /// <summary>Reads a cookie from one persona's isolated cookie jar.</summary>
    /// <param name="id">Persona identifier.</param>
    /// <param name="name">Cookie name.</param>
    /// <returns>The cookie value, or null when missing.</returns>
    public string? GetCookie(PersonaId id, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        lock (_gate)
        {
            var bucket = FindBucket(id);
            return bucket is not null && bucket.Cookies.TryGetValue(name.Trim(), out var value) ? value : null;
        }
    }

    /// <summary>Writes a web-storage item exclusively into one persona's isolated partition.</summary>
    /// <param name="id">Target persona identifier.</param>
    /// <param name="key">Storage key.</param>
    /// <param name="value">Storage value.</param>
    /// <returns>Updated session snapshot, or an error.</returns>
    public Result<PersonaSessionState> SetStorageItem(PersonaId id, string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return PersonaErrors.Invalid.With("Storage key must be non-empty.");
        }

        lock (_gate)
        {
            var bucket = FindBucket(id);
            if (bucket is null)
            {
                return PersonaErrors.NotFound.With($"Persona '{id.Value}' is not active.");
            }

            bucket.Storage[key.Trim()] = value;
            return Snapshot(bucket);
        }
    }

    /// <summary>Reads a web-storage item from one persona's isolated partition.</summary>
    /// <param name="id">Persona identifier.</param>
    /// <param name="key">Storage key.</param>
    /// <returns>The stored value, or null when missing.</returns>
    public string? GetStorageItem(PersonaId id, string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        lock (_gate)
        {
            var bucket = FindBucket(id);
            return bucket is not null && bucket.Storage.TryGetValue(key.Trim(), out var value) ? value : null;
        }
    }

    /// <summary>Clears all cookies and web-storage entries for one persona without affecting sibling personas.</summary>
    /// <param name="id">Target persona identifier.</param>
    /// <returns>Updated empty session snapshot, or not found.</returns>
    public Result<PersonaSessionState> ClearSession(PersonaId id)
    {
        lock (_gate)
        {
            var bucket = FindBucket(id);
            if (bucket is null)
            {
                return PersonaErrors.NotFound.With($"Persona '{id.Value}' is not active.");
            }

            bucket.Cookies.Clear();
            bucket.Storage.Clear();
            return Snapshot(bucket);
        }
    }

    /// <summary>Gets an immutable snapshot of one persona's session state.</summary>
    /// <param name="id">Persona identifier.</param>
    /// <returns>The session snapshot, or not found.</returns>
    public Result<PersonaSessionState> GetSession(PersonaId id)
    {
        lock (_gate)
        {
            var bucket = FindBucket(id);
            return bucket is null
                ? PersonaErrors.NotFound.With($"Persona '{id.Value}' is not active.")
                : Snapshot(bucket);
        }
    }

    /// <summary>Lists immutable snapshots of all active side-by-side personas in registration order.</summary>
    /// <returns>Snapshot list.</returns>
    public IReadOnlyList<PersonaSessionState> ListSessions()
    {
        lock (_gate)
        {
            return [.. _sessions.Select(Snapshot)];
        }
    }

    private Error? ValidateAddition(PersonaPartition partition)
    {
        if (_sessions.Count >= _maxPersonas)
        {
            return PersonaErrors.Invalid.With(
                string.Create(CultureInfo.InvariantCulture, $"Cannot exceed {_maxPersonas} concurrent split personas."));
        }

        if (_sessions.Exists(s => s.Partition.Id == partition.Id))
        {
            return PersonaErrors.DuplicateId.With($"Persona '{partition.Id.Value}' is already active.");
        }

        if (_sessions.Exists(s => string.Equals(s.Partition.StorageKey, partition.StorageKey, StringComparison.OrdinalIgnoreCase)))
        {
            return PersonaErrors.DuplicateStorageKey.With($"Storage key '{partition.StorageKey}' is already in use by another persona.");
        }

        return null;
    }

    private SessionBucket? FindBucket(PersonaId id) => _sessions.FirstOrDefault(s => s.Partition.Id == id);

    private PersonaSessionState Snapshot(SessionBucket bucket) =>
        new(
            bucket.Partition,
            new Dictionary<string, string>(bucket.Cookies, StringComparer.Ordinal),
            new Dictionary<string, string>(bucket.Storage, StringComparer.Ordinal),
            _activeId == bucket.Partition.Id);

    private sealed class SessionBucket(PersonaPartition partition)
    {
        public PersonaPartition Partition { get; } = partition;

        public Dictionary<string, string> Cookies { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> Storage { get; } = new(StringComparer.Ordinal);
    }
}
