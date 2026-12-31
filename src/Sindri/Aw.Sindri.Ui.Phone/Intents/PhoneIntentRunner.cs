using System.Collections.Concurrent;
using System.Security.Cryptography;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>
/// Runs headless intent calls against a paired Mac by borrowing an active <see cref="LinkSession"/> lease when connected (with one transparent fallback to a
/// one-shot tunnel for idempotent reads) or serializing one-shot SSH dials per computer via a single-flight semaphore within 12 s connect / 15 s total bounds.
/// </summary>
internal sealed class PhoneIntentRunner : IDisposable
{
    private readonly PhonePorts _ports;
    private readonly PhoneBook _book;
    private readonly Func<LinkSession?> _sessionProvider;
    private readonly IIntentTelemetry _telemetry;
    private readonly IntentRunnerOptions _options;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<ComputerId, SemaphoreSlim> _dialLocks = new();
    private int _disposed;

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

    /// <summary>Gets or sets an optional factory override for tests that inject a custom <see cref="SindriApiClient"/>.</summary>
    internal Func<SavedComputer, Uri, SindriApiClient>? ApiFactory { get; set; }

    /// <summary>Resolves the target computer by id or case-insensitive name, defaulting to the last-active paired computer.</summary>
    internal Result<(SavedComputer Saved, bool MultipleComputers)> ResolveComputer(string? computerIdOrName)
    {
        var computers = _book.Data.Computers;
        if (computers.Count == 0)
        {
            return new Error("INTENT-NO-COMPUTER", ErrorKind.NotFound, "No computer is paired with Sindri yet.");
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
            ? new Error("INTENT-COMPUTER-NOT-FOUND", ErrorKind.NotFound, $"Couldn't find a paired computer named {query}.")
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
        var resolved = ResolveComputer(computerId);
        if (resolved.IsError)
        {
            Record(intentName, "resolve", "error", started, computerId: null);
            return resolved.Error;
        }

        var plan = new RunPlan(intentName, resolved.Value.Saved, resolved.Value.MultipleComputers, isIdempotentRead, started);
        using var deadlineTimer = new CancellationTokenSource(_options.TotalDeadline, _ports.Clock);
        using var deadlineCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadlineTimer.Token);

        var leased = await TryRunLeasedAsync(plan, action, deadlineCts.Token).ConfigureAwait(false);
        return leased ?? await RunOneShotAsync(plan, action, deadlineTimer.IsCancellationRequested, deadlineCts.Token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _http.Dispose();
        foreach (var gate in _dialLocks.Values)
        {
            gate.Dispose();
        }

        _dialLocks.Clear();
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
        bool alreadyTimedOut,
        CancellationToken deadlineToken)
    {
        if (alreadyTimedOut || deadlineToken.IsCancellationRequested)
        {
            Record(plan.IntentName, "oneshot", "timeout", plan.Started, plan.Saved.Computer.Id.Value);
            return TimeoutError(plan.Saved.Computer.Name);
        }

        var gate = _dialLocks.GetOrAdd(plan.Saved.Computer.Id, static _ => new SemaphoreSlim(1, 1));
        if (!await TryWaitGateAsync(gate, deadlineToken).ConfigureAwait(false))
        {
            Record(plan.IntentName, "oneshot", "timeout", plan.Started, plan.Saved.Computer.Id.Value);
            return TimeoutError(plan.Saved.Computer.Name);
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

    private async Task<Result<T>> DialAndInvokeAsync<T>(
        RunPlan plan,
        Func<IntentRunContext, CancellationToken, Task<Result<T>>> action,
        CancellationToken deadlineToken)
    {
        var environment = new LinkEnvironment(NoOpLinkObserver.Instance, _ports.Clock, _ports.DeviceName)
        {
            KeepTrying = false,
            RandomInt = RandomNumberGenerator.GetInt32,
        };
        var link = new ComputerLink(plan.Saved.Computer, _ports.Link, environment);
        try
        {
            using var connectTimer = new CancellationTokenSource(_options.ConnectTimeout, _ports.Clock);
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(deadlineToken, connectTimer.Token);
            var dialed = await link.ConnectWithoutPairing(connectCts.Token).ConfigureAwait(false);
            var connected = CheckConnected(plan.Saved.Computer.Name, dialed, connectTimer.IsCancellationRequested || deadlineToken.IsCancellationRequested);
            return connected.IsError
                ? connected.Error
                : await InvokeActionAsync(plan, RemoteSindri.Address(connected.Value), usedLease: false, action, deadlineToken).ConfigureAwait(false);
        }
        finally
        {
            await link.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task<Result<T>> InvokeActionAsync<T>(
        RunPlan plan,
        Uri address,
        bool usedLease,
        Func<IntentRunContext, CancellationToken, Task<Result<T>>> action,
        CancellationToken deadlineToken)
    {
        var api = ApiFactory is { } factory
            ? factory(plan.Saved, address)
            : RemoteSindri.Client(_http, _ports.Link.Secrets, plan.Saved.Computer.Id, _ports.Clock, plan.Saved.Computer.Name);
        try
        {
            return await action(new IntentRunContext(plan.Saved, api, address, plan.Multi, usedLease), deadlineToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return TimeoutError(plan.Saved.Computer.Name);
        }
    }

    private static async Task<bool> TryWaitGateAsync(SemaphoreSlim gate, CancellationToken token)
    {
        try
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static Result<int> CheckConnected(string computerName, Result<LinkState> dialed, bool timedOut)
    {
        if (dialed.IsError)
        {
            return new Error("INTENT-LINK-FAILED", ErrorKind.Unavailable, dialed.Error.Message);
        }

        if (dialed.Value.Phase == LinkPhase.Connected && dialed.Value.LocalPort is { } port)
        {
            return port;
        }

        if (timedOut)
        {
            return TimeoutError(computerName);
        }

        return dialed.Value.Failure == LinkFailure.AccessEnded
            ? new Error("INTENT-AUTH-REQUIRED", ErrorKind.Forbidden, $"Open Sindri to pair {computerName} again.")
            : new Error("INTENT-LINK-FAILED", ErrorKind.Unavailable, $"Couldn't connect to {computerName} right now.");
    }

    private static Error TimeoutError(string computerName) =>
        new("INTENT-TIMEOUT", ErrorKind.Timeout, $"{computerName} didn't respond in time.");

    private static bool IsTransientTransportError(Error error) =>
        string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal)
        || error.Kind is ErrorKind.Unavailable or ErrorKind.Timeout;

    private static string OutcomeOf<T>(Result<T> result) =>
        result.IsSuccess ? "ok" : result.Error.Kind == ErrorKind.Timeout ? "timeout" : "error";

    private void Record(string intent, string phase, string outcome, long started, string? computerId)
    {
        var durationMs = (long)_ports.Clock.GetElapsedTime(started).TotalMilliseconds;
        _telemetry.Record(new IntentTelemetryEvent(intent, phase, outcome, Math.Max(0, durationMs), computerId));
    }

    private readonly record struct RunPlan(string IntentName, SavedComputer Saved, bool Multi, bool IsIdempotentRead, long Started);

    private sealed class NoOpLinkObserver : ILinkObserver
    {
        internal static NoOpLinkObserver Instance { get; } = new();

        public void Changed(ComputerId computer, LinkState state)
        {
        }
    }
}
