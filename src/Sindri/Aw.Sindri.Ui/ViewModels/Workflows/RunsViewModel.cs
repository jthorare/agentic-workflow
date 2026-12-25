using System.Collections.ObjectModel;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// One workflow's runs, newest first as the API serves them, under the workflow's name and one line on the revision shown. A workflow with no active revision has no
/// runs list (Sindri refuses it with SND-GRAPH-105); the page says so in its own words instead of showing an error.
/// </summary>
internal sealed partial class RunsViewModel(ISindriApi api, TimeProvider clock) : ObservableObject
{
    /// <summary>The refusal code for a workflow with no active revision.</summary>
    internal const string NotActive = "SND-GRAPH-105";
    /// <summary>How long a Starting placeholder waits for the server's run row before it says the run did not start.</summary>
    internal static readonly TimeSpan StartWait = TimeSpan.FromSeconds(10);

    /// <summary>Raised with the run id when a Starting run's 10 s start deadline passes with no run row. The one timer is here; the list row and the run page both read this.</summary>
    internal event EventHandler<ValueEventArgs<string>>? StartTimedOut;

    private readonly UiContext _ui = new();
    private readonly Dictionary<string, ITimer> _startTimers = new(StringComparer.Ordinal);
    private readonly HashSet<string> _didNotStart = new(StringComparer.Ordinal);

    // The API and the clock, kept as fields so the other parts of this class (RunsViewModel.Paging.cs) read them too.
    private readonly ISindriApi _api = api;
    private readonly TimeProvider _clock = clock;
    private int _reads;
    private int _pageGeneration;   // bumped when another workflow is opened or a re-read says it is off, never by a good re-read of the same one (#4558, #4580)
    private List<RunRowViewModel> _all = [];
    private bool _more;   // the server holds runs older than the ones read (it serves the newest 50): the filters and the count only see these
    private readonly HashSet<string> _ticked = new(StringComparer.Ordinal);   // ticked run ids survive a re-read
    private string _detail = string.Empty;   // the line under the name, without "never run"
    private bool _runsEmpty;   // the last runs read succeeded and listed none
    private readonly List<string> _starting = [];   // runs Run now started whose views row the server has not shown yet: each is drawn as a Starting placeholder until its real row arrives

    /// <summary>The workflow's slug.</summary>
    public string Slug { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>When the open workflow's schedule fires next (#3758): from its last good workflow read (#4188, #4208), else from its list row at open. The graph's Schedule card shows it.</summary>
    internal DateTimeOffset? NextRunAt { get; set; }

    /// <summary>The workflow's name.</summary>
    public string Title { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"Revision 1 of 2 · 2 steps · created by owner" ("2 steps · created by you" with no active revision); empty when the workflow could not be read.</summary>
    public string DetailText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"1 running · 3 runs"; empty until the first answer.</summary>
    public string Head { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The shown revision as a graph at the positions Sindri served, or null until the workflow is read.</summary>
    public WorkflowGraphViewModel? Graph { get; private set => Set(ref field, value); }

    /// <summary>The workflow as last read (the revision it runs, the newest when it is off), or null: run detail draws its graph when the run walked this revision. The graph on the page draws the newest revision.</summary>
    internal WorkflowView? Shown { get; private set { Set(ref field, value); OnChanged(nameof(RunNowText)); OnChanged(nameof(IsArchived)); OnChanged(nameof(ShowsRunNow)); } }

    /// <summary>The runs, newest first.</summary>
    public ObservableCollection<RunRowViewModel> Rows { get; } = [];

    /// <summary>"Reading runs…" until the first answer.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string ReadingText => Labels.WfRunsReading;

    /// <summary>The retry action's words.</summary>
    public string RetryText => Labels.WfTryAgain;
#pragma warning restore CA1822, MA0041

    /// <summary>The Run now button's words: "Run now", "Run revision 1 (live)" while a newer revision is saved but not live, or "Starting…" while its call is on the way.</summary>
    public string RunNowText => IsStarting ? Labels.WfRunNowBusy : Shown is { ActiveRevision: { } active } shown && active < shown.LatestRevision ? Labels.WfRunNowLive(active) : Labels.WfRunNow;

    /// <summary>True while Run now's call is on the way; a second press does nothing.</summary>
    public bool IsStarting { get; private set { Set(ref field, value); OnChanged(nameof(RunNowText)); OnChanged(nameof(CanPressRunNow)); } }

    /// <summary>True when the workflow has an active revision to run: false until the runs read lands, and once it or Run now said the workflow is off.</summary>
    public bool CanRun { get; private set { Set(ref field, value); OnChanged(nameof(CanPressRunNow)); } }

    /// <summary>True when Run now can be pressed: the workflow is on and no call is on the way.</summary>
    public bool CanPressRunNow => CanRun && !IsStarting;

    /// <summary>What the last Run now said (queued, skipped or refused), in words; empty otherwise.</summary>
    public string NoticeText { get; private set { Set(ref field, value); OnChanged(nameof(HasNotice)); } } = string.Empty;

    /// <summary>True when there is a note under the Run now button.</summary>
    public bool HasNotice => NoticeText.Length > 0;

    /// <summary>True until the answer.</summary>
    public bool IsReading { get; private set { Set(ref field, value); OnChanged(nameof(ShowsRunTable)); } }

    /// <summary>True when there are no runs to list.</summary>
    public bool IsEmpty { get; private set { Set(ref field, value); OnChanged(nameof(ShowsRunTable)); } }

    /// <summary>"No runs yet." or "This workflow is off, so it has no runs."; empty otherwise.</summary>
    public string EmptyText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the read failed.</summary>
    public bool IsFailed { get; private set { Set(ref field, value); OnChanged(nameof(ShowsRunTable)); } }

    /// <summary>The sentence for a failed read.</summary>
    public string FailedText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Reads a workflow and its runs together and shows them. The workflow's own read only fills the line under the name, so its failure shows nothing there.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="name">The workflow's name, as the list showed it.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that completes when the runs are shown or the failure is.</returns>
    internal async Task Read(Uri url, string slug, string name, CancellationToken cancellationToken)
    {
        var read = ++_reads;
        if (!string.Equals(Slug, slug, StringComparison.Ordinal))
        {
            (_all, _more, StatusFilter, DateFilter) = ([], false, string.Empty, string.Empty);
            _ticked.Clear();
            Rows.Clear();   // another workflow: none of the old runs stay
            ClearStarting();
            (Head, DetailText, _detail, _runsEmpty) = (string.Empty, string.Empty, string.Empty, false);
            (IsFailed, FailedText, IsEmpty, EmptyText) = (false, string.Empty, false, string.Empty);   // nor does the old one's failure or "off" line
            (CanRun, NoticeText) = (false, string.Empty);   // until this one's runs read says it is on
            (Graph, Shown) = (null, null);
            ForgetOlder();   // nor its older pages
            (_pageGeneration, IsLoadingMore) = (_pageGeneration + 1, false);   // an older page still on the way is the old workflow's: ShowMore drops it, and it holds no button here
        }

        (Slug, Title) = (slug, name);
        IsReading = Rows.Count == 0;
        if (IsReading)
        {
            (IsFailed, FailedText) = (false, string.Empty);   // the old failure line hides while this read is on its way
        }

        var detailRead = _api.Workflow(url, slug, cancellationToken);
        var runsRead = _api.WorkflowRuns(url, slug, cancellationToken);
        await Task.WhenAll(detailRead, runsRead).ConfigureAwait(true);
        var (detail, runs) = (await detailRead.ConfigureAwait(true), await runsRead.ConfigureAwait(true));
        if (read != _reads)
        {
            return;   // a newer read was asked for since
        }

        // An edit made a revision newer than the live one: the graph draws that one (#3303), so a second read asks for it.
        var newest = detail.IsSuccess && detail.Value.ActiveRevision is { } active && active < detail.Value.LatestRevision ? await _api.WorkflowNewest(url, slug, cancellationToken).ConfigureAwait(true) : detail;
        if (read != _reads)
        {
            return;
        }

        Land(detail, newest, runs);
    }

    // Every good read brings the time Sindri serves now, also none (#4188, #4208): an active workflow with no next run draws no chip. The stored time (the
    // list row's at open) is kept only when the read failed.
    private DateTimeOffset? NextFrom(Result<WorkflowView> detail) => detail.IsSuccess ? detail.Value.NextRunAt : NextRunAt;

    // What the two reads said: the line under the name and the graph from the workflow's read, the list (or "off", or the failure) from the runs read.
    private void Land(Result<WorkflowView> detail, Result<WorkflowView> newest, Result<WorkflowRunList> runs)
    {
        IsReading = false;
        (_detail, _runsEmpty) = (detail.IsSuccess ? Detail(detail.Value) : string.Empty, false);
        var drawn = newest.IsSuccess ? newest : detail;   // the newest revision when it was read; else the live one
        NextRunAt = NextFrom(detail);
        (Shown, Graph) = detail.IsSuccess ? (detail.Value, drawn.IsSuccess ? WorkflowGraphViewModel.Keeping(Graph, new WorkflowGraphViewModel(drawn.Value) { NextRunAt = NextRunAt, Clock = _clock }) : Graph) : (Shown, Graph);
        if (runs.IsSuccess)
        {
            CanRun = true;
            Show(runs.Value);
            Paged(runs.Value);
        }
        else if (string.Equals(runs.Error.Code, NotActive, StringComparison.Ordinal))
        {
            Rows.Clear();
            ForgetOlder();
            (_pageGeneration, IsLoadingMore) = (_pageGeneration + 1, false);   // an older page asked for before it was turned off is dropped when it lands (#4580)
            (IsFailed, FailedText, IsEmpty, EmptyText, Head) = (false, string.Empty, true, Labels.WfRunsOff, string.Empty);
            CanRun = false;
        }
        else
        {
            (IsFailed, FailedText, IsEmpty, EmptyText) = (true, Labels.WfRunsFailed(runs.Error), false, string.Empty);
        }

        RefreshDetail();
    }

    /// <summary>Turns Run now off: Sindri said the workflow has no active revision.</summary>
    internal void TurnOff() => CanRun = false;

    /// <summary>Marks Run now's call as on the way, or as done.</summary>
    /// <param name="starting">True while the call is on the way.</param>
    internal void SetStarting(bool starting)
    {
        IsStarting = starting;
        RefreshDetail();
    }

    /// <summary>Shows what Run now said, in words.</summary>
    /// <param name="text">The note; empty clears it.</param>
    internal void Note(string text) => NoticeText = text;

    /// <summary>Words every row's times again from the clock now (the shell's one-second beat calls it).</summary>
    internal void Age() => _all.ForEach(static row => row.Age());

    /// <summary>True while a listed run has not ended.</summary>
    internal bool HasLive => _all.Exists(static row => RunStatus.IsLive(row.Status));

    private void Show(WorkflowRunList list)
    {
        (IsFailed, FailedText, CanRun) = (false, string.Empty, true);
        _all = [.. list.Runs.Select(run => new RunRowViewModel(run, _clock) { IsSelected = _ticked.Contains(run.Id) })];
        _more = list.More;
        foreach (var id in _starting.Where(s => list.Runs.Any(r => string.Equals(r.Id, s, StringComparison.Ordinal))).ToList())
        {
            _ = _starting.Remove(id);   // the real row is here: it replaces the placeholder
            _ = _didNotStart.Remove(id);
            StopStartTimer(id);
        }

        _all.ForEach(Watch);
        Apply();

        var running = list.Runs.Count(r => string.Equals(r.Status, "running", StringComparison.Ordinal));
        Head = list.Runs.Count == 0 ? string.Empty : Labels.WfRunsHead(running, list.Runs.Count, list.More);
        (IsEmpty, EmptyText) = list.Runs.Count == 0 && _starting.Count == 0 ? (true, Labels.WfRunsNone) : (false, string.Empty);
        _runsEmpty = list.Runs.Count == 0;
    }

    // The line under the name says "never run" only while the runs list is empty and no run is starting (#2970): the runs card is below the graph.
    private void RefreshDetail() => DetailText = _runsEmpty && _detail.Length > 0 && _starting.Count == 0 && !IsStarting ? Labels.WfNeverRun(_detail) : _detail;

    // A tick on a row survives a re-read and moves the Compare count.
    private void Watch(RunRowViewModel row) => row.PropertyChanged += (_, e) =>
    {
        if (string.Equals(e.PropertyName, nameof(RunRowViewModel.IsSelected), StringComparison.Ordinal))
        {
            _ = row.IsSelected ? _ticked.Add(row.Id) : _ticked.Remove(row.Id);
            OnSelectionChanged();
        }
    };

    private static string Detail(WorkflowView workflow)
    {
        var nodes = workflow.Spec.ValueKind == JsonValueKind.Object && workflow.Spec.TryGetProperty("nodes", out var list) && list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0;
        return Labels.WfDetail(workflow.Revision, workflow.LatestRevision, nodes, workflow.CreatedBy, workflow.ActiveRevision is not null);
    }
}
