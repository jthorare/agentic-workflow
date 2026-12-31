using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>
/// Runs headless intent calls against a paired Mac by borrowing an active <see cref="LinkSession"/> lease when connected (with one transparent fallback to a
/// one-shot tunnel for idempotent reads) or serializing one-shot SSH dials per computer via a single-flight semaphore within 12 s connect / 15 s total bounds.
/// </summary>
internal sealed partial class PhoneIntentRunner : IDisposable
{
    private readonly PhonePorts _ports;
    private readonly PhoneBook _book;
    private readonly Func<LinkSession?> _sessionProvider;
    private readonly IIntentTelemetry _telemetry;
    private readonly IntentRunnerOptions _options;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<ComputerId, SemaphoreSlim> _dialLocks = new();
    private readonly CancellationTokenSource _shutdownCts = new();
    private readonly Lock _stateLock = new();
    private int _activeCalls;
    private bool _disposed;

    internal PhoneIntentRunner(
        PhonePorts ports,
        PhoneBook book,
        Func<LinkSession?>? sessionProvider = null,
        IIntentTelemetry? telemetry = null,
        IntentRunnerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(ports);
        ArgumentNullException.ThrowIfNull(book);
        _ports = ports;
        _book = book;
        _sessionProvider = sessionProvider ?? (static () => null);
        _telemetry = telemetry ?? NullIntentTelemetry.Instance;
        _options = options ?? IntentRunnerOptions.Default;
        _http = RemoteSindri.Watched(ports.Sindri ?? RemoteSindri.Shared, static () => { });
    }

    /// <summary>Resolves the target computer by id or case-insensitive name, defaulting to the last-active paired computer.</summary>
    internal Result<(SavedComputer Saved, bool MultipleComputers)> ResolveComputer(string? computerIdOrName)
    {
        var computers = _book.Data.Computers;
        if (computers.Count == 0)
        {
            return PhoneIntentErrors.NoComputer.With(PhoneIntentErrors.NoComputer.Title);
        }

        var multi = computers.Count > 1;
        if (string.IsNullOrWhiteSpace(computerIdOrName))
        {
            var picked = computers
                .OrderByDescending(static c => c.LastConnected ?? DateTimeOffset.MinValue)
                .ThenByDescending(static c => c.HasKey)
                .First();
            return (picked, multi);
        }

        var query = computerIdOrName.Trim();
        var match = computers.FirstOrDefault(c => string.Equals(c.Computer.Id.Value, query, StringComparison.Ordinal))
            ?? computers.FirstOrDefault(c => string.Equals(c.Computer.Name.Trim(), query, StringComparison.OrdinalIgnoreCase));
        return match is null
            ? PhoneIntentErrors.ComputerNotFound.With($"Couldn't find a paired computer named {query}.")
            : (match, multi);
    }

    /// <summary>Executes <paramref name="action"/> against Sindri over a leased warm tunnel or a serialized one-shot SSH tunnel.</summary>
    internal async Task<Result<T>> ExecuteAsync<T>(
        string intentName,
        string? computerId,
        bool isIdempotentRead,
        Func<IntentRunContext, CancellationToken, Task<Result<T>>> action,
        CancellationToken cancellationToken = default)
    {
        var started = _ports.Clock.GetTimestamp();
        if (!TryEnterCall())
        {
            Record(intentName, "resolve", "error", started, computerId: null);
            return PhoneIntentErrors.Disposed.With(PhoneIntentErrors.Disposed.Title);
        }

        try
        {
            var resolved = ResolveComputer(computerId);
            if (resolved.IsError)
            {
                Record(intentName, "resolve", "error", started, computerId: null);
                return resolved.Error;
            }

            var plan = new RunPlan(intentName, resolved.Value.Saved, resolved.Value.MultipleComputers, isIdempotentRead, started, cancellationToken);
            using var deadlineTimer = new CancellationTokenSource(_options.TotalDeadline, _ports.Clock);
            using var deadlineCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdownCts.Token, deadlineTimer.Token);

            var leased = await TryRunLeasedAsync(plan, action, deadlineCts.Token).ConfigureAwait(false);
            return leased ?? await RunOneShotAsync(plan, action, deadlineCts.Token).ConfigureAwait(false);
        }
        finally
        {
            ExitCall();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        bool cleanupNow;
        lock (_stateLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            cleanupNow = _activeCalls == 0;
        }

        _shutdownCts.Cancel();
        if (cleanupNow)
        {
            CleanupResources();
        }
    }

    private async Task<Result<T>?> TryRunLeasedAsync<T>(
        RunPlan plan,
        Func<IntentRunContext, CancellationToken, Task<Result<T>>> action,
        CancellationToken deadlineToken)
    {
        Result<T> result;
        using (var lease = _sessionProvider()?.TryAcquireIntentLease(plan.Saved.Computer.Id))
        {
            if (lease is null)
            {
                return null;
            }

            result = await InvokeActionAsync(plan, lease.Address, usedLease: true, action, deadlineToken).ConfigureAwait(false);
        }

        if (plan.IsIdempotentRead && result.IsError && IsTransientTransportError(result.Error) && !deadlineToken.IsCancellationRequested)
        {
            Record(plan.IntentName, "leased", "fallback", plan.Started, plan.Saved.Computer.Id.Value);
            return null;
        }

        Record(plan.IntentName, "leased", OutcomeOf(result), plan.Started, plan.Saved.Computer.Id.Value);
        return result;
    }

    private async Task<Result<T>> RunOneShotAsync<T>(
        RunPlan plan,
        Func<IntentRunContext, CancellationToken, Task<Result<T>>> action,
        CancellationToken deadlineToken)
    {
        if (deadlineToken.IsCancellationRequested)
        {
            var early = CancellationError(plan.Saved.Computer.Name, plan.CallerToken);
            Record(plan.IntentName, "oneshot", OutcomeOf<T>(early), plan.Started, plan.Saved.Computer.Id.Value);
            return early;
        }

        var gate = _dialLocks.GetOrAdd(plan.Saved.Computer.Id, static _ => new SemaphoreSlim(1, 1));
        if (!await TryWaitGateAsync(gate, deadlineToken).ConfigureAwait(false))
        {
            var waited = CancellationError(plan.Saved.Computer.Name, plan.CallerToken);
            Record(plan.IntentName, "oneshot", OutcomeOf<T>(waited), plan.Started, plan.Saved.Computer.Id.Value);
            return waited;
        }

        try
        {
            var result = await DialAndInvokeAsync(plan, action, deadlineToken).ConfigureAwait(false);
            Record(plan.IntentName, "oneshot", OutcomeOf(result), plan.Started, plan.Saved.Computer.Id.Value);
            return result;
        }
        finally
        {
            _ = gate.Release();
        }
    }

    private bool TryEnterCall()
    {
        lock (_stateLock)
        {
            if (_disposed)
            {
                return false;
            }

            _activeCalls++;
            return true;
        }
    }

    private void ExitCall()
    {
        bool cleanupNow;
        lock (_stateLock)
        {
            _activeCalls--;
            cleanupNow = _disposed && _activeCalls == 0;
        }

        if (cleanupNow)
        {
            CleanupResources();
        }
    }

    private void CleanupResources()
    {
        _http.Dispose();
        _shutdownCts.Dispose();
        foreach (var gate in _dialLocks.Values)
        {
            gate.Dispose();
        }

        _dialLocks.Clear();
    }
}
