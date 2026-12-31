using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// One scheduled service on the System page (system spec §2): its cadence, a status word, what it does, its last run, and
/// the catalog's Run now and Pause or Resume as controls for this service. A row lives as long as the service is listed,
/// so a control's outcome survives the re-reads that follow every event.
/// </summary>
/// <param name="name">The service's name.</param>
internal sealed class ServiceRowViewModel(string name) : ObservableObject
{
    /// <summary>The service's name.</summary>
    public string Name { get; } = name;

    /// <summary>"every 5s".</summary>
    public string Every { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>One plain sentence for what it does, or empty for a service the app does not know.</summary>
    public string What
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(Tip));
        }
    } = Labels.ServiceWhat(name);

    /// <summary>The row's tip: the name on line 1, so a trimmed name reads in full, and what the service does under it (#4047).</summary>
    public string Tip => What.Length > 0 ? Name + "\n" + What : Name;

    /// <summary>Why the service is paused or failed, in plain words ("Paused by you, 14:02"), or empty.</summary>
    public string Why
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasWhy));
        }
    } = string.Empty;

    /// <summary>True when <see cref="Why"/> has words.</summary>
    public bool HasWhy => Why.Length > 0;

    /// <summary>Scheduled, Running now, Paused, Overdue or Last run failed.</summary>
    public string Status { get; private set => Set(ref field, value); } = Labels.ServiceScheduled;

    /// <summary>"last run 12:01:30" or "not run yet".</summary>
    public string LastRun { get; private set => Set(ref field, value); } = Labels.ServiceNotRun;

    /// <summary>One tick for the one run returned by the service, none before its first run.</summary>
    public bool HasLastRun { get; private set => Set(ref field, value); }

    /// <summary>True while the service is paused.</summary>
    public bool IsPaused { get; private set => Set(ref field, value); }

    /// <summary>True while a manual run's job is in flight.</summary>
    public bool IsRunning { get; private set => Set(ref field, value); }

    /// <summary>True when the scheduler missed the service's slot.</summary>
    public bool IsOverdue { get; private set => Set(ref field, value); }

    /// <summary>"missed its 12:01 run" while overdue, else empty.</summary>
    public string OverdueDetail { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when its latest run failed.</summary>
    public bool HasFailed { get; private set => Set(ref field, value); }

    /// <summary>The job of the manual run in flight, or empty.</summary>
    public string JobId { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True under the page width where the table keeps three columns.</summary>
    public bool IsCompact { get; private set => Set(ref field, value); }

    /// <summary>True when every column shows.</summary>
    public bool IsWide => !IsCompact;

    /// <summary>The link that opens the running job's sheet.</summary>
    public string ViewJobText { get; } = Labels.ViewJob;

    /// <summary>The link's accessible name.</summary>
    public string ViewJobName { get; } = Labels.ViewJobName(name);

    /// <summary>Raised when View job is pressed; the shell opens the Jobs page on that job's sheet.</summary>
    internal event EventHandler<JobRequestedEventArgs>? JobRequested;

    /// <summary>Asks the shell to open the job of the manual run in flight; does nothing when none is.</summary>
    internal void RequestJob()
    {
        if (JobId.Length > 0)
        {
            JobRequested?.Invoke(this, new JobRequestedEventArgs(new DeepLink(DeepLinkKind.Job, JobId)));
        }
    }

    /// <summary>Sets the row's layout for the page's width.</summary>
    /// <param name="compact">True under the width where the table keeps three columns.</param>
    internal void SetCompact(bool compact)
    {
        IsCompact = compact;
        OnChanged(nameof(IsWide));
    }

    /// <summary>Run now for this service, or null before the catalog is read.</summary>
    public ControlViewModel? Run
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(RunShown));
        }
    }

    /// <summary>Pause for a running schedule, Resume for a paused one; null before the catalog is read.</summary>
    public ControlViewModel? Toggle
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(ToggleShown));
        }
    }

    /// <summary>True when the service allows Run now.</summary>
    public bool RunAllowed
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(RunShown));
        }
    } = true;

    /// <summary>True when Run now is offered: the catalog is read and the service allows it.</summary>
    public bool RunShown => Run is not null && RunAllowed;

    /// <summary>True when the service allows the toggle's action (Pause, or Resume while paused).</summary>
    public bool ToggleAllowed
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(ToggleShown));
        }
    } = true;

    /// <summary>True when Pause or Resume is offered: the catalog is read and the service allows it.</summary>
    public bool ToggleShown => Toggle is not null && ToggleAllowed;

    /// <summary>True when <see cref="Toggle"/> was made for a paused service (it resumes).</summary>
    internal bool ToggleResumes { get; set; }

    /// <summary>Shows the service as the API serves it.</summary>
    /// <param name="view">The row.</param>
    internal void Show(ServiceRowView view)
    {
        Every = Labels.ServiceEvery(view.Every);
        IsPaused = view.Paused;
        IsRunning = !string.IsNullOrEmpty(view.Job);
        HasFailed = view.LastRun is { } run && string.Equals(run.Outcome, "failed", StringComparison.Ordinal);
        JobId = view.Job ?? string.Empty;
        var missed = IsPaused ? null : view.OverdueSince;
        IsOverdue = missed is not null;
        OverdueDetail = missed is { } slot ? Labels.ServiceMissed(StatusText.Clock(slot)) : string.Empty;
        HasLastRun = view.LastRun is not null;
        LastRun = view.LastRun is { } last ? "last run " + StatusText.Time(last.RanAt) : Labels.ServiceNotRun;
        What = string.IsNullOrWhiteSpace(view.Description) ? Labels.ServiceWhat(Name) : view.Description;
        Why = WhyOf(view);
        Status = (IsRunning, IsPaused, HasFailed) switch
        {
            (true, _, _) => Labels.ServiceRunning,
            (false, true, _) => Labels.ServicePaused,
            (false, false, _) when IsOverdue => Labels.ServiceOverdue,
            (false, false, true) => Labels.ServiceLastRunFailed,
            (false, false, false) => Labels.ServiceScheduled,
        };
    }

    private string WhyOf(ServiceRowView view)
    {
        if (view.Paused)
        {
            var pause = Labels.ServicePausedBy(view.PausedBy, view.PausedAt is { } at ? StatusText.Clock(at) : string.Empty);
            return HasFailed ? pause + ". " + Labels.ServiceLastRunFailed + "." : pause;
        }

        return HasFailed ? Labels.ServiceFailedWhy(view.LastRun?.Detail) : string.Empty;
    }
}
