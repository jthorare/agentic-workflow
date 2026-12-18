using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Linear project-backed boards (<see cref="BoardHubViewModel"/>, continued; issue 5524): "+ Add board" project picker, header project badge, and "Sync Linear" action.</summary>
internal sealed partial class BoardHubViewModel
{
    private const string LinearProjectPrefix = "linear:project/";

    private readonly Dictionary<string, string> _projectNames = new(StringComparer.OrdinalIgnoreCase);
    private bool _projectsLoaded;

    /// <summary>Options in the "+ Add board" Linear project picker ("None (manual board)" first, then Linear projects).</summary>
    public ObservableCollection<BoardProjectChoice> ProjectChoices { get; } = [BoardProjectChoice.None];

    /// <summary>Selected Linear project in the "+ Add board" form; picking one auto-fills a blank board name.</summary>
    public BoardProjectChoice? SelectedNewBoardProject
    {
        get;
        set
        {
            var next = value ?? BoardProjectChoice.None;
            if (Equals(field, next))
            {
                return;
            }

            Set(ref field, next);
            if (next.Key is not null && string.IsNullOrWhiteSpace(NewBoardName))
            {
                NewBoardName = next.Name.Length > 80 ? next.Name[..80].TrimEnd() : next.Name;
            }
        }
    } = BoardProjectChoice.None;

    /// <summary>The active board's linked Linear project key, or empty for a manual board.</summary>
    public string ActiveProjectKey { get; private set; } = string.Empty;

    /// <summary>True when the active board is backed by a Linear project.</summary>
    public bool HasProjectLink => ActiveProjectKey.Length > 0;

    /// <summary>Header badge pill text, e.g. "Linear · Checkout rewrite".</summary>
    public string ProjectPillText => HasProjectLink ? Labels.BoardProjectPill(ProjectDisplayName()) : string.Empty;

    /// <summary>True while a manual "Sync Linear" call is in flight.</summary>
    public bool IsSyncingLinear
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(SyncLinearText));
        }
    }

    /// <summary>"Sync Linear" or "Syncing…" while syncing.</summary>
    public string SyncLinearText => IsSyncingLinear ? Labels.BoardSyncingLinear : Labels.BoardSyncLinear;

    /// <summary>Status line shown after a manual "Sync Linear" call, e.g. "Synced 4 issues from Checkout rewrite".</summary>
    public string SyncStatusText
    {
        get;
        private set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(HasSyncStatus));
        }
    } = string.Empty;

    /// <summary>True when a Linear sync status line is shown.</summary>
    public bool HasSyncStatus => SyncStatusText.Length > 0;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>Accessible name for the Linear project picker.</summary>
    public string NewBoardProjectPrompt => Labels.BoardNewProjectPrompt;
#pragma warning restore CA1822, MA0041

    /// <summary>Loads Linear projects from GET /sindri/projects and GET /sindri/projects/linear for the "+ Add board" picker and project badge names.</summary>
    internal async Task LoadLinearProjects(CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        var choices = new List<BoardProjectChoice>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var listed = await _api.Projects(url, all: false, cancellationToken).ConfigureAwait(true);
        if (listed.IsSuccess)
        {
            AddProjectCards(listed.Value.Projects, choices, seen);
            AddProjectCards(listed.Value.Finished, choices, seen);
        }

        var linear = await _api.LinearProjects(url, cancellationToken).ConfigureAwait(true);
        if (linear.IsSuccess)
        {
            AddLinearChoices(linear.Value.Projects, choices, seen);
        }

        _projectsLoaded = true;
        List<BoardProjectChoice> ordered = [BoardProjectChoice.None, .. choices.OrderBy(static c => c.Name, StringComparer.OrdinalIgnoreCase)];
        Patch.To(ProjectChoices, ordered);
        if (SelectedNewBoardProject is null || !ProjectChoices.Contains(SelectedNewBoardProject))
        {
            SelectedNewBoardProject = BoardProjectChoice.None;
        }

        OnChanged(nameof(ProjectPillText));
    }

    /// <summary>Triggers POST /sindri/boards/{board}/sync-linear and refreshes the active board live.</summary>
    internal async Task SyncLinear(CancellationToken cancellationToken)
    {
        if (IsSyncingLinear || !HasProjectLink || _board is not { } boardId || _url is not { } url)
        {
            return;
        }

        IsSyncingLinear = true;
        SyncStatusText = string.Empty;
        try
        {
            var synced = await _api.SyncBoardLinear(url, boardId, cancellationToken).ConfigureAwait(true);
            if (synced.IsError)
            {
                SyncStatusText = Labels.BoardActionFailed("sync Linear issues", synced.Error);
                return;
            }

            SyncStatusText = Labels.BoardSyncedLinear(synced.Value.Total, ProjectDisplayName());
            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            IsSyncingLinear = false;
        }
    }

    /// <summary>Selects a newly created board (e.g. from the Projects page) and refreshes it immediately.</summary>
    internal Task OpenCreatedBoard(string boardId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(boardId);
        _board = boardId;
        OnChanged(nameof(SelectedBoard));
        if (_url is { } url)
        {
            CatchUp = Refresh(url, cancellationToken);
            return CatchUp;
        }

        return Task.CompletedTask;
    }

    private void SetActiveProjectKey(string? projectKey)
    {
        var clean = BoardText.Clean(projectKey);
        if (!string.Equals(ActiveProjectKey, clean, StringComparison.Ordinal))
        {
            ActiveProjectKey = clean;
            Changed(nameof(ActiveProjectKey), nameof(HasProjectLink), nameof(ProjectPillText));
        }

        if (clean.Length > 0 && !_projectsLoaded && _url is not null)
        {
            _ = LoadLinearProjects(CancellationToken.None);
        }
    }

    private void ClearActiveProjectKey()
    {
        ActiveProjectKey = string.Empty;
        SyncStatusText = string.Empty;
        Changed(nameof(ActiveProjectKey), nameof(HasProjectLink), nameof(ProjectPillText));
    }

    private void AddProjectCards(IReadOnlyList<ProjectCardView>? cards, List<BoardProjectChoice> choices, HashSet<string> seen)
    {
        foreach (var card in cards ?? [])
        {
            if (string.Equals(card.Origin, "handMade", StringComparison.Ordinal))
            {
                continue;
            }

            var name = BoardText.Clean(card.Name);
            if (name.Length == 0 || !seen.Add(card.Id))
            {
                continue;
            }

            _projectNames[card.Id] = name;
            choices.Add(new BoardProjectChoice(card.Id, name, FormatChoiceLabel(name, card.Id)));
        }
    }

    private void AddLinearChoices(IReadOnlyList<ProjectLinearChoice>? projects, List<BoardProjectChoice> choices, HashSet<string> seen)
    {
        foreach (var project in projects ?? [])
        {
            var name = BoardText.Clean(project.Name);
            if (name.Length == 0 || !seen.Add(project.Key))
            {
                continue;
            }

            _projectNames[project.Key] = name;
            choices.Add(new BoardProjectChoice(project.Key, name, FormatChoiceLabel(name, project.Key)));
        }
    }

    private string ProjectDisplayName() =>
        _projectNames.TryGetValue(ActiveProjectKey, out var name) ? name : ShortProjectKey(ActiveProjectKey);

    private static string FormatChoiceLabel(string name, string key) => $"{name} ({ShortProjectKey(key)})";

    private static string ShortProjectKey(string key)
    {
        var raw = key.StartsWith(LinearProjectPrefix, StringComparison.Ordinal) ? key[LinearProjectPrefix.Length..] : key;
        return raw.Length > 12 ? raw[..8] + "…" : raw;
    }
}
