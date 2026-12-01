using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Api.Jobs;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The states of the stage (F3 spec 1 §3): No map (the served answer, with a button that builds it) and Building (a build job runs). A refusal that is neither stays the banner.</summary>
internal sealed partial class ContextPageViewModel
{
    private const string NoMapCode = "SND-CONTEXT-030";
    private const string GoneConceptCode = "SND-CONTEXT-200";
    private const string BuildAction = "BuildContextMap";
    private const string JobConflict = "SND-JOB-409";
    private const string Running = "running";
    private string? _buildJob;
    private MapNotReadyView _notReady = MapNotReadyView.None;
    private bool _servedBuilding;
    private IReadOnlyList<string> _repos = [];   // the repositories a no-map answer named; kept so serve's building line keeps the head (#3391)

    /// <summary>The Building state's title: the head only ("Building the map for aw"); the progress is the body, so a long name cannot cut it off (#3463).</summary>
    public string BuildingTitle => _servedBuilding ? BuildingHead()
        : _itemOpened is not null ? Labels.ContextStateBuilding
        : Labels.ContextBuildingFor(_repos);   // why: with no item there is no ticket and no promise of a time (#3391)

    /// <summary>The Building state's whole line for a screen reader: the head and the progress, as the title once held them.</summary>
    public string BuildingName => _servedBuilding ? Labels.ContextBuildingLine(BuildingParts(), BuildingHead()) : BuildingTitle;

    private string BuildingHead() => _itemOpened is null ? Labels.ContextBuildingFor(_repos) : Labels.ContextBuildingFor([]);

    /// <summary>The Building state's body: the progress parts and "last map 2 h ago" when the answer names it; it wraps, so nothing is cut.</summary>
    public string BuildingBody => !_servedBuilding ? (_itemOpened is null ? string.Empty : Labels.ContextStateBuildingBody) : string.Join(" · ", BuildingParts().Concat(_notReady.Building?.LastSyncAt is { } last ? [Labels.ContextLastMap(Age(last))] : []));

    /// <summary>Whether the Building state's body has words.</summary>
    public bool HasBuildingBody => BuildingBody.Length > 0;

    /// <summary>The No map state's title: "No map yet for aw" or "No map yet for 2 repositories" when the answer names them.</summary>
    public string EmptyTitle => _notReady.NoMap?.Repos is { Count: > 0 } repos ? Labels.ContextNoMapRepos(repos) : _itemOpened is null ? Labels.ContextStateEmptyTitle : Labels.ContextStateEmptyItemTitle;

    /// <summary>The button's text that opens the build's job.</summary>
    public string BuildJobText { get; } = Labels.ContextBuildingJob;

    /// <summary>Whether the answer names the build's job (one click opens it).</summary>
    public bool HasBuildJob => _servedBuilding && !string.IsNullOrEmpty(_notReady.Building?.JobId);

    /// <summary>Raised when the build's job is asked for; the shell opens the Jobs page on that job's sheet.</summary>
    internal event EventHandler<ContextJobRequestedEventArgs>? JobRequested;

    /// <summary>Opens the build's job; does nothing when the answer names none.</summary>
    internal void RequestBuildJob()
    {
        if (_servedBuilding && _notReady.Building?.JobId is { Length: > 0 } job)
        {
            JobRequested?.Invoke(this, new ContextJobRequestedEventArgs(new DeepLink(DeepLinkKind.Job, job)));
        }
    }

    private TimeSpan Age(DateTimeOffset at) => Ports.Clock.GetUtcNow() - at;

    // The parts the answer knows, in the order they read: how far, then when it started.
    private IEnumerable<string> BuildingParts()
    {
        if (_notReady.Building is { SourcesDone: { } done, SourcesTotal: { } total })
        {
            yield return Labels.ContextBuildingSources(done, total);
        }

        if (_notReady.Building is { FilesDone: { } filesDone, FilesTotal: { } filesTotal })
        {
            yield return Labels.ContextBuildingFiles(filesDone, filesTotal);
        }

        if ((_notReady.Building?.StartedAt ?? _notReady.NoMap?.FirstRunStartedAt) is { } started)
        {
            yield return Labels.ContextBuildingStarted(Age(started));
        }
    }

    /// <summary>The No map state's body.</summary>
    public string EmptyBody => _itemOpened is not null ? Labels.ContextStateEmptyItemBody
        : _notReady.NoMap?.Repos is { Count: > 1 } repos ? Labels.ContextNoMapReposBody(repos)
        : Labels.ContextStateEmptyBody;

    /// <summary>The build button (the catalog's BuildContextMap), or null before the first no-map answer.</summary>
    public ControlViewModel? BuildControl { get; private set; }

    /// <summary>The banner's one button: the build, when the refusal is "no map yet"; none for a refusal the app cannot fix.</summary>
    public ControlViewModel? ProblemFix => HasProblem && string.Equals(_problemCode, NoMapCode, StringComparison.Ordinal) ? BuildControl ??= MakeBuildControl() : null;

    private string? _problemCode;
    private bool ProblemIsMiss { get; set; }

    // The sentence, its code and its miss mark change together, so none outlives the words it came with.
    private void SetProblem(string text, string? code = null, bool miss = false)
    {
        Problem = text;
        _problemCode = code;
        ProblemIsMiss = miss;
    }

    // A search that found nothing, or several items: the two refusals that read as a plain sentence with Clear (#3677).
    private static bool IsSearchMissCode(string code) =>
        string.Equals(code, "SND-CONTEXT-003", StringComparison.Ordinal) || string.Equals(code, "SND-CONTEXT-037", StringComparison.Ordinal);

    // The banner for a refused read: its plain words, and its code so the banner knows which fix to offer.
    private void ShowProblem(Error error, string? words = null)
    {
        SetProblem(words ?? Labels.ContextProblem(error.Code, error.Message), error.Code, IsSearchMissCode(error.Code));
        OnChanged(nameof(ProblemFix));
    }

    /// <summary>Whether the last read was answered "no map yet".</summary>
    internal bool NoMap { get; private set; }

    /// <summary>Whether a map build is running.</summary>
    internal bool IsBuilding { get; private set; }

    /// <summary>Which overlay covers the stage.</summary>
    internal ContextOverlay Overlay => ContextStates.Overlay(NoMap, IsBuilding);

    /// <summary>Whether the No map overlay shows (the page puts it on the map view only).</summary>
    public bool ShowEmpty => Overlay == ContextOverlay.Empty;

    /// <summary>Whether the Building overlay shows (the page puts it on the map view only).</summary>
    public bool ShowBuilding => Overlay == ContextOverlay.Building;

    /// <summary>Whether a list is on screen under the key hints: neither the No map nor the Building overlay covers it.</summary>
    public bool HasKeyHints => !ShowEmpty && !ShowBuilding;

    // Registered once: after every event the running build is looked at, so the overlay goes when the map is there.
    private void InitStates() => Follow(FollowBuild);

    // A refusal is the No map state when the API says so; a build already running then shows as Building at once.
    private async Task NoteRefusal(Uri api, Error error, CancellationToken cancellationToken)
    {
        NoMap = string.Equals(error.Code, NoMapCode, StringComparison.Ordinal);
        if (!NoMap)
        {
            ChangedStates();
            return;
        }

        SetProblem(string.Empty);   // the overlay says it, not the banner
        BuildControl ??= MakeBuildControl();   // null until the catalog is read; the next no-map answer tries again
        if (!IsBuilding && await BuildRunning(api, cancellationToken).ConfigureAwait(true))
        {
            IsBuilding = true;
        }

        ChangedStates();
    }

    // The whole map's refusal says why there is no map: a running build, or a first build that has started, is the Building overlay (it wins over No map).
    private void NoteNotReady(Error error)
    {
        _notReady = MapNotReadyView.From(error, SindriApiClient.Json);
        if (_notReady.NoMap?.Repos is { Count: > 0 } named)
        {
            _repos = named;
        }

        _servedBuilding = _notReady.Building is not null || _notReady.NoMap?.FirstRunStartedAt is not null;
        if (_servedBuilding)
        {
            IsBuilding = true;
            _buildJob = _notReady.Building?.JobId ?? _buildJob;
        }
        else if (IsBuilding && _buildJob is null)
        {
            IsBuilding = false;
        }

        ChangedStates();
    }

    // A read that found a map ends the No map state; a build that is still running keeps its overlay until its job ends.
    private void NoteRead()
    {
        NoMap = false;
        ChangedStates();
    }

    // Readiness always comes from the catalog: until its BuildContextMap row is read there is no button.
    private ControlViewModel? MakeBuildControl()
    {
        Func<CancellationToken, Task<Result<CommandAcceptedView>>> send = StartBuild;
        return Ports.Catalog.On(BuildAction, subject: string.Empty, send);
    }

    // One press starts one build; a build that is already running is the state the page wanted anyway.
    private async Task<Result<CommandAcceptedView>> StartBuild(CancellationToken cancellationToken)
    {
        if (Ports.ApiUrl() is not { } api)
        {
            return SindriUiErrors.Unreachable.With("Sindri isn't reachable yet");
        }

        var started = await Ports.Api.BuildContextMap(api, cancellationToken).ConfigureAwait(true);
        if (started.IsSuccess)
        {
            _buildJob = started.Value.JobId;
            IsBuilding = true;
        }
        else if (RunningJob(started.Error) is { } running)
        {
            _buildJob = running;   // a build is already going: that is the state the page wanted
            IsBuilding = true;
        }

        ChangedStates();
        return started.Map(s => s.Accepted);
    }

    // Only a 409 that names the running job means a build is going; the job ended otherwise.
    private static string? RunningJob(Error error) => string.Equals(error.Code, JobConflict, StringComparison.Ordinal) && error.Extensions is { } extensions
        ? extensions.Where(e => string.Equals(e.Key, "runningJob", StringComparison.Ordinal)).Select(e => e.Value.GetString()).FirstOrDefault()
        : null;

    private async Task<bool> BuildRunning(Uri api, CancellationToken cancellationToken)
    {
        var jobs = await Ports.Api.Jobs(api, new JobQuery(Running, BuildAction), cancellationToken).ConfigureAwait(true);
        return jobs.IsSuccess && jobs.Value.Jobs.Any(j => string.Equals(j.Kind, BuildAction, StringComparison.Ordinal) && string.Equals(j.State, Running, StringComparison.Ordinal));
    }

    // Looks at the build this page started (or found running); when it has ended the map is read again, and the overlay goes with the answer.
    private async Task FollowBuild(Uri api, CancellationToken cancellationToken)
    {
        if (!IsBuilding)
        {
            return;
        }

        if (_servedBuilding && _buildJob is null)
        {
            await ReadMapTop(cancellationToken).ConfigureAwait(true);   // the answer, not a job, says when the first build is over
            return;
        }

        var ended = _buildJob is { } id
            ? await Ports.Api.Job(api, id, cancellationToken).ConfigureAwait(true) is { IsSuccess: true } job && !string.Equals(job.Value.State, Running, StringComparison.Ordinal)
            : !await BuildRunning(api, cancellationToken).ConfigureAwait(true);
        if (!ended)
        {
            return;
        }

        (IsBuilding, _buildJob, _servedBuilding, _notReady) = (false, null, false, MapNotReadyView.None);
        NoMap = false;
        ChangedStates();
        await ReadMapTop(cancellationToken).ConfigureAwait(true);   // the map that was missing or building is the whole map now
        if (AnchorText.Length > 0)
        {
            await Submit(cancellationToken).ConfigureAwait(true);
        }
    }

    private void ChangedStates()
    {
        OnChanged(nameof(NoMap));
        OnChanged(nameof(IsBuilding));
        OnChanged(nameof(BuildingTitle));
        OnChanged(nameof(BuildingName));
        OnChanged(nameof(BuildingBody));
        OnChanged(nameof(HasBuildingBody));
        OnChanged(nameof(EmptyTitle));
        OnChanged(nameof(EmptyBody));
        OnChanged(nameof(HasBuildJob));
        OnChanged(nameof(Overlay));
        OnChanged(nameof(ShowEmpty));
        OnChanged(nameof(ShowBuilding));
        OnChanged(nameof(HasKeyHints));
        OnChanged(nameof(ShowWhole));
        OnChanged(nameof(ShowWholeStatus));
        OnChanged(nameof(BuildControl));
        OnChanged(nameof(HasProblem));
        OnChanged(nameof(Problem));
        OnChanged(nameof(ProblemFix));
    }
}
