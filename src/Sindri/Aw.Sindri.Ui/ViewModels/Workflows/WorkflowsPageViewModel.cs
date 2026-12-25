using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// The Workflows page, read-only (#2258 PR 17 part 1): the workflows with their state and who changed them, one workflow's runs, and one run's detail. The three levels
/// share the page; Back goes up one. The page reads over HTTP only, when it is shown and when a level is opened, and keeps no logic of Sindri's.
/// </summary>
internal sealed partial class WorkflowsPageViewModel : ObservableObject
{
    /// <summary>The text size setting as a factor (Settings sets it): the graph canvases lay their cards out at it.</summary>
    public double TextScale { get; internal set => Set(ref field, value); } = 1;

    private enum Level
    {
        List,
        Runs,
        Run,
        Compare,
    }

    private const string RunAlreadyEnded = "SND-GRAPH-107";

    private readonly TimeProvider _clock;
    private int _reads;
    private Uri? _url;
    private Level _level = Level.List;

    // True when an event on one run's level skipped the list read; Back reads it then.
    private bool _listBehind;

    /// <summary>The page over its ports.</summary>
    /// <param name="api">The API.</param>
    /// <param name="clock">The clock the ages run on.</param>
    /// <param name="clipboard">Where a failed run's fix copies its command; null shows no copy button.</param>
    internal WorkflowsPageViewModel(ISindriApi api, TimeProvider clock, IClipboard? clipboard = null)
    {
        (Api, _clock) = (api, clock);
        Runs = new RunsViewModel(api, clock);
        Run = new RunDetailViewModel(api, clock, clipboard) { EditStep = EditFailedStep, Reran = OpenRerun, RunRevision = (revision, token) => AskOrStart(revision, reopenRunPage: true, token), WorkflowGone = () => Runs.IsArchived, RunnableRevision = () => Runs.CanRun && !Runs.IsArchived && Runs.Shown is { ActiveRevision: not null } shown ? shown.LatestRevision : null, SavedRevision = () => Runs.IsArchived ? null : Runs.Shown?.LatestRevision };
        Editor = new OpsEditor(api) { LastRunId = () => Runs.Rows.FirstOrDefault(static r => r.IsShownStatus)?.Id };   // the newest run gives the "/" picker its sample values (#3033)
        GraphEdit = new GraphEditViewModel(Editor, Runs, () => _url) { OpenNewStep = BeginNewStep };   // made with the page, not on first read: the canvas's Delete key raises on the graph, and the edit bar must already be listening
        Runs.StartTimedOut += (_, e) => Run.MarkDidNotStart(e.Value);   // one start deadline, owned by the runs model: the run page reads it, it starts no timer of its own
        Runs.PropertyChanged += (_, e) => { if (string.Equals(e.PropertyName, nameof(Runs.Title), StringComparison.Ordinal)) { NotifyCrumb(); } };
        Run.PropertyChanged += (_, e) => { if (string.Equals(e.PropertyName, nameof(Run.Id), StringComparison.Ordinal)) { NotifyCrumb(); } };
        WatchEditor();
        WatchFindings();
    }

    /// <summary>The API the page reads.</summary>
    internal ISindriApi Api { get; }

    /// <summary>The page's name.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string Title => Labels.Workflows;

    /// <summary>What the page is for, in one line.</summary>
    public string Purpose => Labels.WfPurpose;

    /// <summary>"Reading workflows…" until the first answer.</summary>
    public string ReadingText => Labels.WfReading;

    /// <summary>What the page says when an answer can't be read.</summary>
    public string UnreadableText => Labels.WfUnreadable;

    /// <summary>The retry action's words.</summary>
    public string RetryText => Labels.WfTryAgain;

    /// <summary>The header's big title: the page on the list, the workflow's name on its runs, the run's id on a run.</summary>
    public string PageTitle => _level switch { Level.Runs => Runs.Title, Level.Run => Run.Id, Level.Compare => Runs.Title, Level.List => Labels.Workflows, _ => Labels.Workflows };

    /// <summary>The crumb's accessible name: where it goes ("Back to Workflows"; "Back to Morning check's run" on a run opened through "Open that run").</summary>
    public string CrumbName => ReturnRun is null ? Labels.WfBackTo(CrumbText) : CrumbText;

    /// <summary>The crumb above the title: "Workflows" from a workflow's runs, the workflow's name from a run; on a run opened through "Open that run" it says where it goes, as its accessible name does (#4672).</summary>
    public string CrumbText => ReturnRun is { } back ? Labels.WfBackToRunOf(back.Title) : _level is Level.Run or Level.Compare ? Runs.Title : Labels.Workflows;

    private void NotifyCrumb()
    {
        OnChanged(nameof(PageTitle));
        OnChanged(nameof(CrumbText));
        OnChanged(nameof(CrumbName));
    }

#pragma warning restore CA1822, MA0041

    /// <summary>The workflows, by slug as the API serves them.</summary>
    public ObservableCollection<WorkflowRowViewModel> Rows { get; } = [];

    /// <summary>"2 workflows · 1 active"; empty until the first list.</summary>
    public string Head { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the head has a count to show (at least one workflow).</summary>
    public bool HasHead { get; private set { Set(ref field, value); OnChanged(nameof(ShowsListHead)); } }

    /// <summary>True when the list's counts show beside the title: on the list only, never beside one workflow's or run's title.</summary>
    public bool ShowsListHead => IsList && HasHead;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The empty state's create action: "New workflow".</summary>
    public string NewWorkflowText => Labels.WfNew;

    /// <summary>The line before the agent command.</summary>
    public string AgentRouteLead => Labels.WfAgentRoute;

    /// <summary>The command an agent runs to make a workflow, shown as mono text.</summary>
    public string AgentRouteCommand => Labels.WfAgentCommand;
#pragma warning restore CA1822, MA0041

    /// <summary>True until the first answer.</summary>
    public bool IsReading { get; private set => Set(ref field, value); } = true;

    /// <summary>True when the list is empty.</summary>
    public bool IsEmpty { get; private set => Set(ref field, value); }

    /// <summary>The sentence for an empty list; empty otherwise.</summary>
    public string EmptyText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True while the answer can't be read by this build.</summary>
    public bool IsUnreadable { get; private set => Set(ref field, value); }

    /// <summary>True when the last read of the list failed (not unreadable); the old rows, if any, stay under the line.</summary>
    public bool IsFailed { get; private set => Set(ref field, value); }

    /// <summary>The sentence for a failed read.</summary>
    public string FailedText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True on the list of workflows.</summary>
    public bool IsList => _level == Level.List;

    /// <summary>Words the shown runs' "N ago" again from the clock now (the shell's one-second beat calls it).</summary>
    internal void Age()
    {
        Runs.Age();
        Run.Age();
    }

    /// <summary>True while the page shows a run that has not ended: the shell reads it again on every beat of the follow, since the views may still be behind the end event.</summary>
    internal bool HasLive => (_level == Level.Runs && Runs.HasLive) || (_level == Level.Run && Run.IsLive);

    /// <summary>True on one workflow's runs.</summary>
    public bool IsRuns => _level == Level.Runs;

    /// <summary>True on one run's detail.</summary>
    public bool IsRun => _level == Level.Run;

    /// <summary>The open workflow's runs.</summary>
    public RunsViewModel Runs { get; }

    /// <summary>The open run.</summary>
    public RunDetailViewModel Run { get; }

    /// <summary>The page was shown: reads the level open on it again, and the list under it unless that level is one run (whose screen shows nothing from the list; Back reads it then).</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that completes when what the page shows is read.</returns>
    internal async Task Show(Uri url, CancellationToken cancellationToken)
    {
        _url = url;
        if (_linkedRun is { } linked)
        {
            await OpenLinkedRun(url, linked, cancellationToken).ConfigureAwait(true);
            return;
        }

        if (_level == Level.Run)
        {
            _listBehind = true;   // the runs level's Activate and Pause read the list's row: Back to it reads the list first
            await Run.Read(url, Run.Id, cancellationToken).ConfigureAwait(true);
            return;
        }

        await ReadList(url, cancellationToken).ConfigureAwait(true);
        if (_level == Level.Runs)
        {
            await ReadRuns(url, Runs.Slug, Runs.Title, cancellationToken).ConfigureAwait(true);
        }
    }

    /// <summary>Reads the list again (the Try again action).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the list is shown.</returns>
    internal Task Retry(CancellationToken cancellationToken) => _url is { } url ? ReadList(url, cancellationToken) : Task.CompletedTask;

    /// <summary>Reads the open workflow's runs again (the runs level's Try again).</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that completes when the runs are shown or the failure is.</returns>
    internal Task RetryRuns(CancellationToken cancellationToken) => _url is { } url ? ReadRuns(url, Runs.Slug, Runs.Title, cancellationToken) : Task.CompletedTask;

    /// <summary>Reads the open workflow's next page of older runs and appends it (the runs level's Show older runs, #3305).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the page is shown or the failure is.</returns>
    internal Task ShowOlderRuns(CancellationToken cancellationToken) => _url is { } url ? Runs.ShowMore(url, cancellationToken) : Task.CompletedTask;

    /// <summary>Reads the open run again (the run level's Try again).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the run is shown or the failure is.</returns>
    internal Task RetryRun(CancellationToken cancellationToken) => _url is { } url ? Run.Read(url, Run.Id, cancellationToken) : Task.CompletedTask;

    /// <summary>The page was left: it returns to its list and a read on its way is not wanted.</summary>
    internal void Leave()
    {
        _reads++;
        ForgetLink();
        Runs.ForgetStarting();   // the start deadlines stop with the page (#3702)
        Run.ForgetStarting();
        SetLevel(Level.List);
    }

    /// <summary>Opens a workflow's runs.</summary>
    /// <param name="slug">The workflow.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that completes when the runs are shown.</returns>
    internal Task OpenWorkflow(string slug, CancellationToken cancellationToken)
    {
        SetLevel(Level.Runs);
        CloseEditor();
        var row = Rows.FirstOrDefault(r => string.Equals(r.Slug, slug, StringComparison.Ordinal));
        var name = row?.NameText ?? slug;
        Runs.NextRunAt = row?.NextRunAt;   // the Schedule card's next-run chip (#3758)
        if (_url is not { } url)
        {
            return Task.CompletedTask;
        }

        if (!string.Equals(Runs.Slug, slug, StringComparison.Ordinal))
        {
            CloseRunInput();
            Run.ForgetStarting();   // another workflow: the run page no longer awaits the old one's run (Runs.Read clears its own)
        }

        var read = ReadRuns(url, slug, name, cancellationToken);   // sets the slug before its first await, so the buttons below read the right row
        ForgetStateNote();
        return read;
    }

    /// <summary>Opens a run's detail.</summary>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the run is shown.</returns>
    internal Task OpenRun(string runId, CancellationToken cancellationToken)
    {
        SetLevel(Level.Run);
        Run.Shape = Runs.Shown;
        return _url is { } url ? Run.Open(url, runId, cancellationToken) : Task.CompletedTask;
    }

    /// <summary>Goes up one level: a run to its workflow's runs, runs to the list.</summary>
    internal void Back()
    {
        SetLevel(_level is Level.Run or Level.Compare ? Level.Runs : Level.List);
        if (_level == Level.Runs && _url is { } runsUrl)
        {
            _ = ReadRuns(runsUrl, Runs.Slug, Runs.Title, CancellationToken.None);   // a run that ended while its page was open finished on that page only: the table's row catches up (#4504)
        }

        if (_listBehind && _url is { } url)
        {
            // An event came while one run was open: the rows (and the buttons they decide) catch up. The read is not awaited, so until it
            // answers (one loopback round trip) whether Activate and Pause are offered on the runs level goes by the old list row (OpenRow).
            _ = ReadList(url, CancellationToken.None);
        }
    }

    private void SetLevel(Level level)
    {
        if (_level == level)
        {
            return;
        }

        (var left, _level) = (_level, level);
        if (left == Level.Run)
        {
            Run.ForgetSeen();   // before OpenRun sets its own: it changes the level first
        }

        CloseRunInput();   // the form was about the workflow on screen
        ForgetDelete(left == Level.List);   // the confirm was about the workflow on screen: leaving its level closes it. The notice goes only when the list is left
        CloseEditor();   // the sheet edits the workflow it was opened on: leaving the runs level ends it, so Save never writes to the wrong one
        OnChanged(nameof(IsList));
        OnChanged(nameof(ShowsHeaderNew));
        NotifyCrumb();
        OnChanged(nameof(IsRuns));
        OnChanged(nameof(IsRun));
        OnChanged(nameof(IsCompare));
        OnChanged(nameof(ShowsListHead));
        OnChanged(nameof(ShowsDetailState));
        OnChanged(nameof(DetailStateText));
        OnChanged(nameof(DetailChipWord));
        OnChanged(nameof(DetailChipGlyph));
        OnChanged(nameof(DetailChipTone));
        NotifyStateButtons();
    }
}
