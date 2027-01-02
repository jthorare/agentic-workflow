using System.Collections.ObjectModel;
using Aw.Kernel;
using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>
/// The Projects page (projects page spec §3, issue 3717): the owner's projects as rows in a view (keys 1 to 4), sorted and grouped (by health unless the owner
/// picks another), two folds, and the served sentence for an empty or unavailable list. It reads while it is the page shown, on every event, and keeps its
/// projects by id across reads. The server owns the order of Last activity, the health and its reason, and the sentence.
/// </summary>
internal sealed partial class ProjectsPageViewModel : ObservableObject, IDisposable
{
    private readonly Dictionary<string, ProjectCardViewModel> _cards = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ProjectGroupViewModel> _groups = new(StringComparer.Ordinal);   // by grouping and key, so a group keeps its rows' controls across reads
    private readonly ISindriApi _api;
    private readonly TimeProvider _clock;
    private readonly string _paletteKey;
    private int _reads;
    private CancellationTokenSource? _shown;
    private Uri? _url;

    /// <summary>Makes the page.</summary>
    /// <param name="api">Sindri's API.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="paletteKey">The palette's key as the search field says it: "⌘K" on macOS, "Ctrl+K" elsewhere.</param>
    internal ProjectsPageViewModel(ISindriApi api, TimeProvider clock, string paletteKey)
    {
        (_api, _clock, _paletteKey) = (api, clock, paletteKey);
        KeyHints = Hints(Labels.ProjectsKeyHints(_paletteKey));
        Triage = new ProjectsTriageViewModel(api, clock);
        Triage.CountChanged += (_, _) =>
        {
            if (_list is { } list)
            {
                CountTabs(list);
            }
        };
        Triage.ConnectRequested += (_, _) => RequestConnect();
        Triage.BackRequested += (_, _) => SetView(ProjectView.NeedsMe);
        WatchFolds();
    }

    /// <summary>The Triage tab's view model (#5249).</summary>
    public ProjectsTriageViewModel Triage { get; }

    /// <summary>The page's name.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string Title => Labels.ProjectsPageTitle;

    /// <summary>"Reading projects…" until the first answer.</summary>
    public string ReadingText => Labels.ReadingProjects;

    /// <summary>The button that adds a project.</summary>
    public string AddText => Labels.ProjectsAddButton;

    /// <summary>The button that opens Connections to connect Linear.</summary>
    public string ConnectText => Labels.LinearConnect;
#pragma warning restore CA1822, MA0041

    /// <summary>True until the first answer.</summary>
    public bool IsLoading { get; private set => Set(ref field, value); } = true;

    /// <summary>The sources' freshness and the Linear viewer, joined with " · ".</summary>
    public string Freshness { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when a source is failing: the line is tinted.</summary>
    public bool FreshnessFailing { get; private set => Set(ref field, value); }

    /// <summary>The served empty sentence, as served; null when none.</summary>
    public string? Sentence { get; private set => Set(ref field, value); }

    /// <summary>True when the sentence is about a missing Linear key or Linear not connected: the empty card or the banner offers Connect Linear.</summary>
    public bool ShowsConnect { get; private set => Set(ref field, value); }

    /// <summary>True when there are no cards and a sentence: the dashed block.</summary>
    public bool IsEmptyBlock { get; private set => Set(ref field, value); }

    /// <summary>True when there are cards and a sentence: the banner.</summary>
    public bool IsBanner { get; private set => Set(ref field, value); }

    /// <summary>Whether the banner is a plain note, not an error (#4588): the served tone is "note"; a missing or unknown tone keeps the red look.</summary>
    public bool BannerIsNote { get; private set => Set(ref field, value); }

    /// <summary>True when the quiet "Linear not connected" line shows instead of a red box (#3719).</summary>
    public bool ShowsLinearNote { get; private set => Set(ref field, value); }

    /// <summary>True when the served list says Linear is not set up.</summary>
    public bool IsLinearMissing { get; private set; }

    /// <summary>The quiet line's words.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string LinearNote => Labels.LinearNotConnected;
#pragma warning restore CA1822, MA0041

    /// <summary>True when Context is failing: cards show their name and origin chip only.</summary>
    public bool NamesOnly { get; private set => Set(ref field, value); }

    /// <summary>The groups of the view shown that have rows, in order.</summary>
    public ObservableCollection<ProjectGroupViewModel> Groups { get; } = [];

    /// <summary>Done and canceled projects.</summary>
    public ProjectFoldViewModel Finished { get; } = new(Labels.ProjectsFinishedTitle, Labels.ProjectsFinishedWhy);

    /// <summary>Projects the owner hid.</summary>
    public ProjectFoldViewModel Hidden { get; } = new(Labels.ProjectsHiddenTitle, string.Empty);

    /// <summary>True when the page is wide enough for the Agents column.</summary>
    public bool ShowsAgents { get; private set => Set(ref field, value); } = true;

    /// <summary>True when the page is wide enough for the Items and Target columns and the health reason; narrower, a row keeps its name, PRs, Blocked on and Active.</summary>
    public bool ShowsWide { get; private set => Set(ref field, value); } = true;

    /// <summary>True when the page is wide enough for the words Sort and Group in the bar's two menu buttons; narrower, the buttons show only their values.</summary>
    public bool ShowsBarLabels
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(SearchPlaceholder));
        }
    } = true;

    /// <summary>The last read's failure line; empty when the last read worked.</summary>
    public string Error { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>A card asked for its sheet (a click, Enter).</summary>
    internal event EventHandler<ProjectOpenRequestedEventArgs>? OpenRequested;

    /// <summary>A write closed a sheet: the view moves focus.</summary>
    internal event EventHandler<ProjectFocusEventArgs>? FocusRequested;

    /// <summary>Add project was pressed: the shell opens the Add project sheet.</summary>
    internal event EventHandler? AddRequested;

    /// <summary>Asks the shell to open the Add project sheet.</summary>
    internal void RequestAdd() => AddRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Asks the shell to open a card's sheet.</summary>
    /// <param name="link">The card's link.</param>
    internal void RequestOpen(DeepLink link) => OpenRequested?.Invoke(this, new ProjectOpenRequestedEventArgs(link));

    /// <summary>The page's row of a project, by id, for the sheet's notes; null when the page holds none.</summary>
    /// <param name="id">The project's id.</param>
    /// <returns>The row, or null.</returns>
    internal ProjectCardViewModel? CardOf(string id) => _cards.GetValueOrDefault(id);

    /// <summary>The catch-up read started by the last show.</summary>
    internal Task CatchUp { get; private set; } = Task.CompletedTask;

    /// <summary>True while the page is the one shown.</summary>
    internal bool IsActive { get; private set; }

    /// <summary>The page's width changed: from 868 px every column, from 808 every one but Agents, narrower the name, PRs, Blocked on and Active.</summary>
    /// <param name="width">The width in px.</param>
    internal void SetPageWidth(double width)
    {
        ShowsAgents = width >= Labels.ProjectsAgentsFrom;
        ShowsWide = width >= Labels.ProjectsWideFrom;
        ShowsBarLabels = width >= Labels.ProjectsBarLabelsFrom;
    }

    /// <summary>Re-reads the list (on connect and on every event); while the page isn't shown it only remembers where the API is.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the list is shown.</returns>
    internal Task Refresh(Uri url, CancellationToken cancellationToken)
    {
        _url = url;
        return IsActive ? Read(url, cancellationToken) : Task.CompletedTask;
    }

    /// <summary>The page was shown or hidden; becoming the page shown reads at once.</summary>
    /// <param name="shown">True while the Projects page is the page.</param>
    internal void SetShown(bool shown)
    {
        var was = IsActive;
        IsActive = shown;
        if (shown && !was && _url is { } url)
        {
            _shown = new CancellationTokenSource();
            CatchUp = CatchUpRead(url, _shown.Token);
        }
        else if (!shown)
        {
            _reads++;   // a read already on its way is not wanted
            Dispose();
        }
    }

    /// <summary>Cancels the read started when the page was shown.</summary>
    public void Dispose()
    {
        _shown?.Cancel();
        _shown?.Dispose();
        _shown = null;
    }

    // The read made when the page is shown, awaited by CatchUp so nothing about it is unobserved: a leave cancels it, any other failure is drawn as a failed read.
    private async Task CatchUpRead(Uri url, CancellationToken cancellationToken)
    {
        try
        {
            await Read(url, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // the page was left
        }
        catch (HttpRequestException e)
        {
            Fail(SindriUiErrors.Unreachable.With(e.Message));
        }
    }

    private async Task Read(Uri url, CancellationToken cancellationToken)
    {
        var read = ++_reads;
        var list = await _api.Projects(url, all: false, cancellationToken).ConfigureAwait(true);
        if (read != _reads)
        {
            return;   // a newer read was asked for since, or the page was left: its answer is the one to show
        }

        if (list.IsSuccess)
        {
            await Triage.Load(url, cancellationToken).ConfigureAwait(true);
            if (read != _reads)
            {
                return;
            }

            Show(list.Value);
            return;
        }

        Fail(list.Error);
    }

    private void Fail(Error error)
    {
        IsLoading = false;   // the last good answer stays under the line
        Error = Labels.ProjectsFailed(error);
    }

    private void Show(ProjectList list)
    {
        (IsLoading, Error) = (false, string.Empty);
        // Sindri's own failing row is said once, on the line above the rows (ProjectsPageViewModel.Rows.cs FactsMissingText), so the freshness line leaves it out.
        var sources = list with { Freshness = [.. list.Freshness.Where(f => !string.Equals(f.Source, "sindri", StringComparison.Ordinal))] };
        FreshnessFailing = sources.Freshness.Any(f => string.Equals(f.State, "failing", StringComparison.Ordinal));
        Freshness = ProjectsLinear.Freshness(sources);
        NamesOnly = list.Freshness.Any(f => string.Equals(f.Source, "context", StringComparison.Ordinal) && string.Equals(f.State, "failing", StringComparison.Ordinal));
        (Sentence, ShowsConnect) = (ProjectsLinear.Sentence(list, _clock.GetUtcNow()), ProjectsLinear.OffersConnect(list));
        IsEmptyBlock = list.Projects.Count == 0 && list.Empty is not null;
        // Linear not set up is not a failure: a quiet line with Connect, never the red box (#3719, #4085).
        IsLinearMissing = string.Equals(list.EmptyCode, "linear-missing", StringComparison.Ordinal);
        ShowsLinearNote = !IsEmptyBlock && IsLinearMissing;
        IsBanner = list.Projects.Count > 0 && list.Empty is not null && !ShowsLinearNote;
        BannerIsNote = string.Equals(list.EmptyTone, "note", StringComparison.Ordinal);
        FactsMissing = ProjectRows.FactsMissing(list);
        DefaultView(list);
        _list = list;

        var present = new HashSet<string>(list.Projects.Concat(list.Finished).Concat(list.Hidden).Select(c => c.Id), StringComparer.Ordinal);
        foreach (var gone in _cards.Keys.Where(k => !present.Contains(k)).ToList())
        {
            _ = _cards.Remove(gone);
        }

        // Every served project has its card whatever the view draws, so CardOf finds a project the current view leaves out (a sheet opened on it by link).
        foreach (var served in list.Projects.Concat(list.Finished).Concat(list.Hidden))
        {
            _ = Card(served);
        }

        Arrange();
    }

    private ProjectCardViewModel Card(ProjectCardView served)
    {
        if (_cards.TryGetValue(served.Id, out var kept))
        {
            kept.Update(served);
        }
        else
        {
            kept = _cards[served.Id] = new ProjectCardViewModel(served, _clock, _api, () => _url);
        }

        kept.NamesOnly = NamesOnly;
        kept.FactsMissing = FactsMissing;
        kept.InNeedsMe = View == ProjectView.NeedsMe;
        return kept;
    }
}
