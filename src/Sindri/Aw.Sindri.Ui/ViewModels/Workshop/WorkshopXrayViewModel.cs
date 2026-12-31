using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Contracts.Workshop;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// Option/Alt X-Ray overlay view model for the Workshop page (row 122).
/// Fetches and formats correlated HTTP/handler/SQL traces from GET /sindri/workshop/runs/{id}/xray.
/// Ported from Clawban, blood/workshop/xray.blood and blood/screens/workshop/screen.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
/// </summary>
/// <param name="api">Sindri's HTTP API client.</param>
/// <param name="url">Sindri's current base URL, or null while offline.</param>
/// <param name="activeAddress">Optional current URL shown in the Workshop web view to prefer its matching run.</param>
internal sealed class WorkshopXrayViewModel(ISindriApi api, Func<Uri?> url, Func<string?>? activeAddress = null) : ObservableObject
{
    private int _round;

    /// <summary>True while Option/Alt is held down over the Workshop page.</summary>
    public bool IsHeld
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(IsOpen));
        }
    }

    /// <summary>True when pinned open via the explicit X-Ray toolbar button.</summary>
    public bool IsPinned
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(IsOpen));
        }
    }

    /// <summary>True while the X-Ray overlay should be visible (held or pinned).</summary>
    public bool IsOpen => IsHeld || IsPinned;

    /// <summary>True while fetching the latest X-Ray snapshot.</summary>
    public bool IsLoading
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasEmptyState));
        }
    }

    /// <summary>Status or empty-state message shown in the overlay.</summary>
    public string StatusText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasEmptyState));
        }
    } = Labels.WorkshopXrayNoRun;

    /// <summary>Loopback endpoint caption (OTLP / front-door URL, never tokens), or empty.</summary>
    public string EndpointLine
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasEndpointLine));
        }
    } = string.Empty;

    /// <summary>True when an endpoint caption is available.</summary>
    public bool HasEndpointLine => EndpointLine.Length > 0;

    /// <summary>Correlated trace rows, newest first.</summary>
    public IReadOnlyList<WorkshopXrayRow> Entries
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasEntries));
            OnChanged(nameof(HasEmptyState));
        }
    } = [];

    /// <summary>True when at least one correlated entry is displayed.</summary>
    public bool HasEntries => Entries.Count > 0;

    /// <summary>True when no entries are displayed and the empty/offline state should show.</summary>
    public bool HasEmptyState => !IsLoading && !HasEntries && StatusText.Length > 0;

    /// <summary>The run id whose traces are currently displayed, or null.</summary>
    public string? ActiveRunId { get; private set => Set(ref field, value); }

    /// <summary>Sets whether Option/Alt is currently held and refreshes traces when opening.</summary>
    /// <param name="held">True when Option/Alt is held.</param>
    /// <param name="cancellationToken">Cancels the fetch.</param>
    /// <returns>Completes when any triggered refresh ends.</returns>
    internal Task SetHeld(bool held, CancellationToken cancellationToken = default)
    {
        var wasOpen = IsOpen;
        IsHeld = held;
        return !wasOpen && IsOpen ? Refresh(cancellationToken) : Task.CompletedTask;
    }

    /// <summary>Toggles the pinned X-Ray overlay (keyboard and button accessibility parity).</summary>
    /// <param name="cancellationToken">Cancels the fetch.</param>
    /// <returns>Completes when any triggered refresh ends.</returns>
    internal Task Toggle(CancellationToken cancellationToken = default)
    {
        var wasOpen = IsOpen;
        IsPinned = !IsPinned;
        if (!IsPinned)
        {
            IsHeld = false;
        }

        return !wasOpen && IsOpen ? Refresh(cancellationToken) : Task.CompletedTask;
    }

    /// <summary>Closes the X-Ray overlay and invalidates any in-flight fetch.</summary>
    internal void Close()
    {
        _round++;
        IsHeld = false;
        IsPinned = false;
        IsLoading = false;
    }

    /// <summary>Fetches the active Workshop run and its correlated X-Ray traces.</summary>
    /// <param name="cancellationToken">Cancels the API calls.</param>
    /// <returns>Completes when the overlay state is updated.</returns>
    internal async Task Refresh(CancellationToken cancellationToken = default)
    {
        var round = ++_round;
        if (url() is not { } apiUrl)
        {
            ApplyEmpty(Labels.WorkshopXrayOffline);
            return;
        }

        IsLoading = true;
        try
        {
            await FetchXrayAsync(apiUrl, round, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            if (round == _round)
            {
                IsLoading = false;
            }
        }
    }

    private async Task FetchXrayAsync(Uri apiUrl, int round, CancellationToken cancellationToken)
    {
        var runs = await api.ListWorkshopRuns(apiUrl, cancellationToken).ConfigureAwait(true);
        if (round != _round)
        {
            return;
        }

        if (runs.IsError)
        {
            ApplyEmpty(Labels.WorkshopXrayOffline);
            return;
        }

        if (PickRun(runs.Value.Runs, activeAddress?.Invoke()) is not { } run)
        {
            ApplyEmpty(Labels.WorkshopXrayNoRun);
            return;
        }

        var xray = await api.GetWorkshopXray(apiUrl, run.Id, cancellationToken).ConfigureAwait(true);
        if (round != _round)
        {
            return;
        }

        if (xray.IsError)
        {
            ApplyEmpty(xray.Error.Kind == ErrorKind.Unavailable ? Labels.WorkshopXrayOffline : Labels.WorkshopXrayNoTraces);
            return;
        }

        ApplySnapshot(xray.Value);
    }

    private void ApplyEmpty(string message)
    {
        ActiveRunId = null;
        EndpointLine = string.Empty;
        Entries = [];
        StatusText = message;
    }

    private void ApplySnapshot(WorkshopXrayView snapshot)
    {
        ActiveRunId = snapshot.RunId;
        EndpointLine = FormatEndpoint(snapshot.OtelEndpoint, snapshot.FrontDoorUrl);
        List<WorkshopXrayRow> rows = [.. (snapshot.Entries ?? []).Select(WorkshopXrayRow.From)];
        Entries = rows;
        StatusText = FormatStatus(rows, snapshot.SpanCount);
    }

    private static string FormatStatus(List<WorkshopXrayRow> rows, int spanCount)
    {
        if (rows.Count == 0)
        {
            return Labels.WorkshopXrayNoTraces;
        }

        var summary = rows.TrueForAll(static row => row.TraceId is null)
            ? string.Create(CultureInfo.InvariantCulture, $"{rows.Count} HTTP {(rows.Count == 1 ? "request" : "requests")}")
            : string.Create(CultureInfo.InvariantCulture, $"{rows.Count} {(rows.Count == 1 ? "trace" : "traces")}");
        return spanCount == 0
            ? summary
            : string.Create(CultureInfo.InvariantCulture, $"{summary} · {spanCount} {(spanCount == 1 ? "span" : "spans")}");
    }

    private static string FormatEndpoint(string? otel, string? frontDoor) =>
        !string.IsNullOrWhiteSpace(otel) ? $"OTLP {otel}"
        : !string.IsNullOrWhiteSpace(frontDoor) ? $"Proxy {frontDoor}"
        : string.Empty;

    private static WorkshopRunView? PickRun(IReadOnlyList<WorkshopRunView>? runs, string? currentAddress)
    {
        if (runs is null || runs.Count == 0)
        {
            return null;
        }

        var active = runs.Where(static r => string.Equals(r.State, "ready", StringComparison.OrdinalIgnoreCase)
            || string.Equals(r.State, "starting", StringComparison.OrdinalIgnoreCase)).ToList();
        if (active.Count == 0)
        {
            return null;
        }

        if (TryPort(currentAddress) is { } port)
        {
            var matched = active.FirstOrDefault(r => TryPort(r.Url) == port || TryPort(r.FrontDoorUrl) == port);
            if (matched is not null)
            {
                return matched;
            }
        }

        return active[^1];
    }

    private static int? TryPort(string? raw) =>
        !string.IsNullOrWhiteSpace(raw) && Uri.TryCreate(raw, UriKind.Absolute, out var parsed) && parsed.Port > 0 ? parsed.Port : null;
}
