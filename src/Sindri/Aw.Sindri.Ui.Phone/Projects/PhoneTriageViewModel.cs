using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Contracts.Linear;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>The Linear issues that wait for a decision, and the switch that lets Sindri start on new ones by itself. That switch changes the computer's settings, so it asks for the owner.</summary>
internal sealed class PhoneTriageViewModel : ObservableObject
{
    private const string Feature = "Linear triage";

    private readonly PhoneTabContext _context;
    private readonly Action _changed;
    private readonly List<PhoneTriageRow> _all = [];
    private LinearTriageQueue? _queue;
    private string _search = string.Empty;
    private int _generation;

    /// <summary>The triage queue of one computer.</summary>
    /// <param name="context">The computer.</param>
    /// <param name="changed">Told when the number of issues changed.</param>
    internal PhoneTriageViewModel(PhoneTabContext context, Action changed)
    {
        (_context, _changed) = (context, changed);
        Retry = new PhoneCommand(Load);
        SwitchOnCall = new PhoneCommand(Switch);
    }

    public ObservableCollection<PhoneTriageRow> Rows { get; } = [];

    public bool IsLoading { get; private set => Set(ref field, value); }

    public string? Problem { get; private set => Set(ref field, value); }

    /// <summary>Gets what the last tap did, or null.</summary>
    public string? Said { get; private set => Set(ref field, value); }

    /// <summary>Gets the title of an empty queue: no Linear, nothing to triage, or nothing that matches.</summary>
    public string? Empty { get; private set => Set(ref field, value); }

    public string? EmptyHint { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the search is what leaves nothing.</summary>
    public bool IsNoMatch { get; private set => Set(ref field, value); }

    public string? Snoozed { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the switch shows: Linear is connected.</summary>
    public bool HasOnCall => _queue?.Connected == true;

    public bool IsOnCall => _queue?.OnCall.Enabled == true;

    public string OnCallTitle => $"{Labels.ProjectsTriageOnCallHeading}: {(IsOnCall ? Labels.ProjectsTriageOnCallOn : Labels.ProjectsTriageOnCallOff)}";

    public string OnCallHint => IsOnCall
        ? $"Sindri starts {_queue?.OnCall.WorkflowSlug} for each new bug of {Who}. It never merges or closes by itself."
        : "You decide on each issue. Turn it on and Sindri starts on new bugs by itself.";

    public string SwitchLabel => IsSwitching ? "Changing…" : IsOnCall ? "Turn off auto-triage" : "Turn on auto-triage";

    public string SwitchHint => _context.BiometricGate.Guidance ?? _context.BiometricGate.Label;

    public bool IsSwitching
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(SwitchLabel));
            OnChanged(nameof(CanSwitch));
        }
    }

    public bool CanSwitch => !IsSwitching;

    public string? OnCallProblem { get; private set => Set(ref field, value); }

    public PhoneCommand Retry { get; }

    public PhoneCommand SwitchOnCall { get; }

    internal int Count => _all.Count;

    internal bool WasRead => _queue is not null;

    private string Who => _queue?.OnCall.AssigneeName is { Length: > 0 } name ? UntrustedText.Line(name) : "yours";

    internal async Task Load()
    {
        var generation = ++_generation;
        IsLoading = _queue is null;
        var read = await _context.Api.LinearTriage(_context.Address(), CancellationToken.None).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }

        IsLoading = false;
        if (read.IsError)
        {
            Problem = ProjectWords.Failed(_context, read.Error, Feature);
            return;
        }

        (Problem, _queue) = (null, read.Value);
        ShowQueue(read.Value);
    }

    internal void Search(string search)
    {
        _search = search;
        ShowRows();
    }

    private void ShowQueue(LinearTriageQueue queue)
    {
        var now = _context.Clock.GetUtcNow();
        var known = _all.ToDictionary(static r => r.Key, StringComparer.Ordinal);
        _all.Clear();
        foreach (var issue in queue.Connected ? queue.Items : [])
        {
            var row = known.GetValueOrDefault(issue.Key) ?? new PhoneTriageRow(issue, Act);
            row.Show(issue, now);
            _all.Add(row);
        }

        Snoozed = queue.SnoozedCount > 0 ? string.Create(CultureInfo.InvariantCulture, $"{queue.SnoozedCount} snoozed") : null;
        ShowSwitch();
        ShowRows();
        _changed();
    }

    private void ShowSwitch()
    {
        foreach (var name in (string[])[nameof(HasOnCall), nameof(IsOnCall), nameof(OnCallTitle), nameof(OnCallHint), nameof(SwitchLabel)])
        {
            OnChanged(name);
        }
    }

    private void ShowRows()
    {
        Patch.To(Rows, _search.Length == 0 ? _all : [.. _all.Where(r => r.Matches(_search))]);
        IsNoMatch = _all.Count > 0 && Rows.Count == 0;
        (Empty, EmptyHint) = _queue switch
        {
            null => (null, null),
            { Connected: false } => ("Linear isn't connected", "Connect it in Sindri on the computer, under Connections. Its triage issues then show here."),
            _ when IsNoMatch => ($"No issue matches “{_search}”", null),
            _ when Rows.Count == 0 => (Labels.ProjectsTriageClearTitle, "New Linear issues show here until you decide on them."),
            _ => (null, null),
        };
    }

    private async Task Act(PhoneTriageRow row, string action)
    {
        if (row.IsBusy)
        {
            return;
        }

        (row.Problem, row.IsBusy, Said) = (null, true, null);
        try
        {
            var body = new LinearTriageActBody(action, row.ClientId(action));
            var done = await _context.Api.ActLinearTriage(_context.Address(), row.Key, body, CancellationToken.None).ConfigureAwait(true);
            if (done.IsError)
            {
                row.Problem = "Not done. " + ProjectWords.Failed(_context, done.Error, Feature) + " You can tap again.";
                return;
            }

            Said = UntrustedText.Block(done.Value.Message);
            _generation++;   // why: a read that began before this tap would bring the issue back
            _ = _all.Remove(row);
            ShowRows();
            _changed();
        }
        finally
        {
            row.IsBusy = false;
        }

        await Load().ConfigureAwait(true);
    }

    private async Task Switch()
    {
        if (_queue is not { Connected: true } queue)
        {
            return;
        }

        var on = !queue.OnCall.Enabled;
        (OnCallProblem, Said, IsSwitching) = (null, null, true);
        try
        {
            var target = new WriteTarget("boards.triage", ShortSha: null, on ? "Turn on auto-triage" : "Turn off auto-triage");
            if (await _context.BiometricGate.Confirm(target, CancellationToken.None).ConfigureAwait(true) is null)
            {
                OnCallProblem = ProjectWords.NotConfirmed(_context.BiometricGate);
                return;
            }

            var done = await _context.Api.SetLinearTriageOnCall(_context.Address(), on, CancellationToken.None).ConfigureAwait(true);
            if (done.IsError)
            {
                OnCallProblem = ProjectWords.Failed(_context, done.Error, Feature);
                return;
            }

            _generation++;
            _queue = (_queue ?? queue) with { OnCall = done.Value.OnCall };
            Said = done.Value.OnCall.Enabled ? "Auto-triage is on. Issues that wait now stay yours to decide." : "Auto-triage is off.";
            ShowSwitch();
        }
        finally
        {
            IsSwitching = false;
        }
    }
}
