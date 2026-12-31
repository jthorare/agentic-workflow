using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Contracts.Linear;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>
/// View model for Projects &gt; Triage (#5249): displays synced Linear triage issues, per-row Accept / Start bug-to-pr /
/// Snooze / Duplicate / Decline actions, an On-Call Auto-Triage status/toggle banner, and clean Connected-Empty / Disconnected states.
/// </summary>
internal sealed class ProjectsTriageViewModel(ISindriApi api, TimeProvider clock) : ObservableObject
{
    private readonly List<ProjectsTriageRowViewModel> _all = [];
    private Uri? _url;
    private string _search = string.Empty;
    private int _snoozedCount;

    /// <summary>Raised when the active triage count changes so the parent page updates its tab badge.</summary>
    internal event EventHandler? CountChanged;

    /// <summary>Raised after an action removes a row, with its former index in <see cref="Rows"/> so the view can restore keyboard focus.</summary>
    internal event EventHandler<ValueEventArgs<int>>? RowRemoved;

    /// <summary>Raised when the owner clicks Connect Linear in the disconnected state.</summary>
    internal event EventHandler? ConnectRequested;

    /// <summary>Raised when the owner clicks Back to Needs me in the clear-queue empty state.</summary>
    internal event EventHandler? BackRequested;

    /// <summary>Visible triage rows matching the current search filter.</summary>
    public ObservableCollection<ProjectsTriageRowViewModel> Rows { get; } = [];

    /// <summary>True when Linear is connected in Context.</summary>
    public bool Connected { get; private set => Set(ref field, value); }

    /// <summary>True once at least one load finished.</summary>
    public bool Loaded { get; private set => Set(ref field, value); }

    /// <summary>Total active triage rows (before search filtering), shown on the Triage tab badge.</summary>
    public int TotalCount => _all.Count;

    /// <summary>True when On-Call Auto-Triage is enabled in the profile.</summary>
    public bool OnCallEnabled { get; private set => Set(ref field, value); }

    /// <summary>True while toggling On-Call Auto-Triage.</summary>
    public bool IsTogglingOnCall { get; private set => Set(ref field, value); }

    /// <summary>True when the On-Call toggle button can be clicked.</summary>
    public bool CanToggleOnCall => Connected && !IsTogglingOnCall;

    /// <summary>Short badge word ('On' or 'Off').</summary>
    public string OnCallBadge => OnCallEnabled ? Labels.ProjectsTriageOnCallOn : Labels.ProjectsTriageOnCallOff;

    /// <summary>Detail sentence on the On-Call Auto-Triage banner.</summary>
    public string OnCallSummary { get; private set => Set(ref field, value); } = "Manual triage only. Turn on to auto-start bug-to-pr for incoming on-call Linear bugs.";

    /// <summary>On-Call toggle button text.</summary>
    public string OnCallToggleText => OnCallEnabled ? Labels.ProjectsTriageTurnOff : Labels.ProjectsTriageTurnOn;

    /// <summary>Accessible name for the On-Call toggle button.</summary>
    public string OnCallToggleName => OnCallEnabled ? "Turn off On-Call Auto-Triage" : "Turn on On-Call Auto-Triage";

    /// <summary>Heading for the On-Call Auto-Triage banner.</summary>
#pragma warning disable CA1822, MA0041
    public string OnCallHeading => Labels.ProjectsTriageOnCallHeading;

    public string DisconnectedTitle => Labels.ProjectsTriageDisconnectedTitle;

    public string DisconnectedBody => Labels.ProjectsTriageDisconnectedBody;

    public string ConnectText => Labels.LinearConnect;

    public string ClearTitle => Labels.ProjectsTriageClearTitle;

    public string ClearBody => Labels.ProjectsTriageClearBody;

    public string BackText => Labels.ProjectsBackToNeedsMe;
#pragma warning restore CA1822, MA0041

    /// <summary>Confirmation message from the last triage action or toggle.</summary>
    public string Notice { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Error message from the last failed read/write; rows stay visible underneath.</summary>
    public string Error { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Count of locally snoozed issues, when greater than 0.</summary>
    public string SnoozedText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when at least one triage issue is currently snoozed.</summary>
    public bool HasSnoozed => SnoozedText.Length > 0;

    /// <summary>True when showing the disconnected Connect Linear card.</summary>
    public bool ShowDisconnected => Loaded && !Connected && Error.Length == 0;

    /// <summary>True when Linear is connected and the triage queue has no active issues.</summary>
    public bool ShowClearEmpty => Loaded && Connected && TotalCount == 0;

    /// <summary>True when Linear is connected and triage rows are visible.</summary>
    public bool ShowRows => Connected && Rows.Count > 0;

    internal async Task Load(Uri url, CancellationToken cancellationToken)
    {
        _url = url;
        var answer = await api.LinearTriage(url, cancellationToken).ConfigureAwait(true);
        if (answer.IsError)
        {
            HandleLoadFailure(answer.Error);
            return;
        }

        ApplyQueue(answer.Value);
    }

    internal void Filter(string search)
    {
        _search = search.Trim();
        ApplyFilter();
    }

    internal void RequestConnect() => ConnectRequested?.Invoke(this, EventArgs.Empty);

    internal void RequestBack() => BackRequested?.Invoke(this, EventArgs.Empty);

    internal async Task Act(ProjectsTriageRowViewModel row, string action, CancellationToken cancellationToken)
    {
        if (_url is not { } url || row.IsBusy)
        {
            return;
        }

        row.SetBusy(busy: true);
        Error = string.Empty;
        try
        {
            var body = new LinearTriageActBody(action, Guid.NewGuid().ToString("D"));
            var answer = await api.ActLinearTriage(url, row.Key, body, cancellationToken).ConfigureAwait(true);
            if (answer.IsError)
            {
                Error = $"{row.Key}: {UntrustedText.Block(answer.Error.Message)}";
                return;
            }

            CompleteAction(row.Key, action, answer.Value.Message);
        }
        finally
        {
            row.SetBusy(busy: false);
        }
    }

    internal async Task ToggleOnCall(CancellationToken cancellationToken)
    {
        if (_url is not { } url || IsTogglingOnCall || !Connected)
        {
            return;
        }

        IsTogglingOnCall = true;
        OnChanged(nameof(CanToggleOnCall));
        Error = string.Empty;
        try
        {
            var target = !OnCallEnabled;
            var answer = await api.SetLinearTriageOnCall(url, target, cancellationToken).ConfigureAwait(true);
            if (answer.IsError)
            {
                Error = UntrustedText.Block(answer.Error.Message);
                return;
            }

            ApplyOnCall(answer.Value.OnCall);
            Notice = answer.Value.OnCall.Enabled
                ? (answer.Value.Baselined ? "On-Call Auto-Triage is on (existing backlog baselined)." : "On-Call Auto-Triage is on.")
                : "On-Call Auto-Triage is off (existing cards and history preserved).";
        }
        finally
        {
            IsTogglingOnCall = false;
            OnChanged(nameof(CanToggleOnCall));
        }
    }

    private void CompleteAction(string key, string action, string message)
    {
        var removedIndex = FindRowIndex(key);
        Notice = message;
        if (string.Equals(action, "snooze", StringComparison.Ordinal))
        {
            _snoozedCount++;
            UpdateSnoozed();
        }

        _ = _all.RemoveAll(r => string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));
        ApplyFilter();
        CountChanged?.Invoke(this, EventArgs.Empty);
        RowRemoved?.Invoke(this, new ValueEventArgs<int>(removedIndex));
    }

    private int FindRowIndex(string key)
    {
        for (var i = 0; i < Rows.Count; i++)
        {
            if (string.Equals(Rows[i].Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return 0;
    }

    private void UpdateSnoozed()
    {
        SnoozedText = _snoozedCount > 0 ? string.Create(CultureInfo.InvariantCulture, $"{_snoozedCount} snoozed") : string.Empty;
        OnChanged(nameof(HasSnoozed));
    }

    private void HandleLoadFailure(Error error)
    {
        Loaded = true;
        if (error.Kind == ErrorKind.NotFound)
        {
            Connected = false;
            Error = string.Empty;
            _snoozedCount = 0;
            UpdateSnoozed();
            _all.Clear();
            ApplyFilter();
            RaiseVisibility();
            return;
        }

        Error = string.IsNullOrEmpty(error.Message) ? error.Code : UntrustedText.Block(error.Message);
        RaiseVisibility();
    }

    private void ApplyQueue(LinearTriageQueue queue)
    {
        Loaded = true;
        Error = string.Empty;
        if (!queue.Connected)
        {
            Notice = string.Empty;
        }

        Connected = queue.Connected;
        ApplyOnCall(queue.OnCall);
        _snoozedCount = queue.SnoozedCount;
        UpdateSnoozed();

        var now = clock.GetUtcNow();
        _all.Clear();
        foreach (var item in queue.Items)
        {
            _all.Add(new ProjectsTriageRowViewModel(item, now));
        }

        ApplyFilter();
        RaiseVisibility();
        CountChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyOnCall(LinearTriageOnCall onCall)
    {
        OnCallEnabled = onCall.Enabled;
        var who = string.IsNullOrWhiteSpace(onCall.AssigneeName) ? "you" : UntrustedText.Line(onCall.AssigneeName);
        var dest = string.IsNullOrWhiteSpace(onCall.DestinationSummary) ? "profile repo" : onCall.DestinationSummary;
        OnCallSummary = onCall.Enabled
            ? $"Watching {who} · auto-starts {onCall.WorkflowSlug} -> {dest} · never auto-merges or auto-closes"
            : $"Manual triage only · turn on to auto-start {onCall.WorkflowSlug} for incoming bugs ({dest})";
        OnChanged(nameof(OnCallBadge));
        OnChanged(nameof(OnCallToggleText));
        OnChanged(nameof(OnCallToggleName));
        OnChanged(nameof(CanToggleOnCall));
    }

    private void ApplyFilter()
    {
        Patch.To(Rows, _search.Length == 0 ? _all : [.. _all.Where(r => r.Matches(_search))]);
        RaiseVisibility();
    }

    private void RaiseVisibility()
    {
        OnChanged(nameof(TotalCount));
        OnChanged(nameof(CanToggleOnCall));
        OnChanged(nameof(ShowDisconnected));
        OnChanged(nameof(ShowClearEmpty));
        OnChanged(nameof(ShowRows));
    }
}
