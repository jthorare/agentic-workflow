using System.Collections.ObjectModel;
using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// View model for the 2–3 branch Multiverse view: coordinates click-to-switch Master Driver, desktop-preserving
/// page zoom, synced-hands toggle, safe missing-target pause banner, and live divergence highlights.
/// </summary>
#pragma warning disable MA0182 // why: standalone Workshop ViewModel wired by the stage shell PR to avoid merge conflicts
internal sealed class MultiverseViewModel : ObservableObject
{
    private const int MinWorlds = 2;
    private const int MaxWorlds = 3;
    private const double MinLogicalWidth = 1024.0;
    private const double MaxLogicalWidth = 1440.0;
    private const double MinPageZoom = 0.25;
    private const double MaxPageZoom = 1.0;

    private double _logicalWidth = 1200.0;

    /// <summary>Participating 2–3 branch worlds.</summary>
    public ObservableCollection<MultiverseWorldRow> Worlds { get; } = [];

    /// <summary>Divergence rows comparing each candidate branch world against the Master Driver.</summary>
    public ObservableCollection<MultiverseDivergenceRow> Divergences { get; } = [];

    /// <summary>Identifier of the active Master Driver world, or null before loading.</summary>
    public string? MasterWorldId { get; private set => Set(ref field, value); }

    /// <summary>True when semantic interactions on the Master Driver broadcast to follower worlds.</summary>
    public bool SyncedHands { get; private set => Set(ref field, value); } = true;

    /// <summary>True when replay is safely paused because a semantic target was missing in a branch world.</summary>
    public bool IsPaused
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanDispatch));
        }
    }

    /// <summary>Human-readable pause banner shown when <see cref="IsPaused"/> is true.</summary>
    public string PausedBanner { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Validation error shown when an invalid world list or switch is attempted.</summary>
    public string ErrorMessage
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasError));
        }
    } = string.Empty;

    /// <summary>True when <see cref="ErrorMessage"/> is non-empty.</summary>
    public bool HasError => ErrorMessage.Length > 0;

    /// <summary>True when synced replay can run (2–3 worlds loaded, synced hands on, not paused).</summary>
    public bool CanDispatch => Worlds.Count is >= MinWorlds and <= MaxWorlds && SyncedHands && !IsPaused;

    /// <summary>True when any candidate branch world diverged from the Master Driver.</summary>
    public bool HasDivergence => Divergences.Any(static d => d.Diverged);

    /// <summary>Loads 2 or 3 branch worlds into the Multiverse view and selects the first as Master Driver.</summary>
    /// <param name="worlds">2–3 worlds to display.</param>
    /// <param name="logicalWidth">Desktop logical width in points (clamped to [1024, 1440]).</param>
    /// <returns>True when loaded.</returns>
    internal bool LoadWorlds(IReadOnlyList<(string Id, string Branch, string Label)> worlds, double logicalWidth = 1200.0)
    {
        ArgumentNullException.ThrowIfNull(worlds);
        if (worlds.Count is < MinWorlds or > MaxWorlds)
        {
            ErrorMessage = string.Create(CultureInfo.InvariantCulture, $"Multiverse requires {MinWorlds} to {MaxWorlds} branch worlds.");
            return false;
        }

        var distinctIds = new HashSet<string>(worlds.Select(static w => w.Id), StringComparer.Ordinal);
        if (distinctIds.Count != worlds.Count)
        {
            ErrorMessage = "Each Multiverse world must have a unique id.";
            return false;
        }

        var safeLogical = double.IsFinite(logicalWidth) ? logicalWidth : 1200.0;
        _logicalWidth = Math.Clamp(safeLogical, MinLogicalWidth, MaxLogicalWidth);
        Worlds.Clear();
        Divergences.Clear();
        for (var i = 0; i < worlds.Count; i++)
        {
            var (id, branch, label) = worlds[i];
            Worlds.Add(new MultiverseWorldRow(id, branch, string.IsNullOrWhiteSpace(label) ? branch : label, i == 0, 0.5));
        }

        MasterWorldId = Worlds[0].Id;
        IsPaused = false;
        PausedBanner = string.Empty;
        ErrorMessage = string.Empty;
        OnChanged(nameof(CanDispatch));
        OnChanged(nameof(HasDivergence));
        return true;
    }

    /// <summary>Click-to-switch Master Driver to another loaded branch world.</summary>
    /// <param name="worldId">World id to promote to Master Driver.</param>
    /// <returns>True when switched.</returns>
    internal bool SwitchMaster(string worldId)
    {
        var found = Worlds.Any(w => string.Equals(w.Id, worldId, StringComparison.Ordinal));
        if (!found)
        {
            ErrorMessage = $"World '{worldId}' is not in this Multiverse view.";
            return false;
        }

        MasterWorldId = worldId;
        for (var i = 0; i < Worlds.Count; i++)
        {
            var isMaster = string.Equals(Worlds[i].Id, worldId, StringComparison.Ordinal);
            if (Worlds[i].IsMaster != isMaster)
            {
                Worlds[i] = Worlds[i] with { IsMaster = isMaster };
            }
        }

        ErrorMessage = string.Empty;
        return true;
    }

    /// <summary>Toggles synchronized semantic replay across follower worlds.</summary>
    internal void ToggleSyncedHands()
    {
        SyncedHands = !SyncedHands;
        OnChanged(nameof(CanDispatch));
    }

    /// <summary>Computes desktop-preserving zoom across all loaded panes for <paramref name="totalWidth"/> points.</summary>
    /// <param name="totalWidth">Total horizontal viewport width.</param>
    /// <returns>Computed zoom factor in [0.25, 1.0].</returns>
    internal double ConfigureViewport(double totalWidth)
    {
        if (Worlds.Count == 0)
        {
            return 0.5;
        }

        var zoom = double.IsFinite(totalWidth) && totalWidth > 0.0
            ? Math.Round(
                Math.Clamp(
                    Math.Max(240.0, (totalWidth - ((Worlds.Count - 1) * 8.0)) / Worlds.Count) / _logicalWidth,
                    MinPageZoom,
                    MaxPageZoom),
                2,
                MidpointRounding.AwayFromZero)
            : 0.5;
        for (var i = 0; i < Worlds.Count; i++)
        {
            Worlds[i] = Worlds[i] with { PageZoom = zoom };
        }

        return zoom;
    }

    /// <summary>Enters safe missing-target pause state and highlights the affected branch pane.</summary>
    /// <param name="worldId">World that lacked the semantic target.</param>
    /// <param name="branch">Branch name of that world.</param>
    /// <param name="anchor">Ranked semantic anchor label.</param>
    internal void PauseForMissingTarget(string worldId, string branch, string anchor)
    {
        for (var i = 0; i < Worlds.Count; i++)
        {
            if (string.Equals(Worlds[i].Id, worldId, StringComparison.Ordinal))
            {
                Worlds[i] = Worlds[i] with { MissingAnchor = anchor };
            }
        }

        PausedBanner = $"Paused: '{anchor}' was not found in branch '{branch}'.";
        IsPaused = true;
    }

    /// <summary>Clears the missing-target pause state and removes missing-anchor badges from all panes.</summary>
    internal void Resume()
    {
        for (var i = 0; i < Worlds.Count; i++)
        {
            if (Worlds[i].MissingAnchor is not null)
            {
                Worlds[i] = Worlds[i] with { MissingAnchor = null };
            }
        }

        PausedBanner = string.Empty;
        IsPaused = false;
    }

    /// <summary>Replaces the displayed divergence list and updates <see cref="HasDivergence"/>.</summary>
    /// <param name="divergences">Latest divergence rows.</param>
    internal void UpdateDivergences(IReadOnlyList<MultiverseDivergenceRow> divergences)
    {
        ArgumentNullException.ThrowIfNull(divergences);
        Divergences.Clear();
        foreach (var row in divergences)
        {
            Divergences.Add(row);
        }

        OnChanged(nameof(HasDivergence));
    }
}
#pragma warning restore MA0182
