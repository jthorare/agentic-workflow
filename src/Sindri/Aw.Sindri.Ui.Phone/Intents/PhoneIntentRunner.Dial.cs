using System.Security.Cryptography;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>One-shot SSH dialing, cancellation/timeout classification, and telemetry helpers for <see cref="PhoneIntentRunner"/>.</summary>
internal sealed partial class PhoneIntentRunner
{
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
            var connected = CheckConnected(plan, dialed, connectTimer.IsCancellationRequested || deadlineToken.IsCancellationRequested);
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
        var api = RemoteSindri.Client(_http, _ports.Link.Secrets, plan.Saved.Computer.Id, _ports.Clock, plan.Saved.Computer.Name);
        try
        {
            return await action(new IntentRunContext(plan.Saved, api, address, plan.Multi, usedLease), deadlineToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return CancellationError(plan.Saved.Computer.Name, plan.CallerToken);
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

    private Result<int> CheckConnected(RunPlan plan, Result<LinkState> dialed, bool canceledOrTimedOut)
    {
        if (dialed.IsError)
        {
            return PhoneIntentErrors.LinkFailed.With(dialed.Error.Message);
        }

        if (dialed.Value.Phase == LinkPhase.Connected && dialed.Value.LocalPort is { } port)
        {
            return port;
        }

        if (canceledOrTimedOut)
        {
            return CancellationError(plan.Saved.Computer.Name, plan.CallerToken);
        }

        var name = plan.Saved.Computer.Name;
        return dialed.Value.Failure == LinkFailure.AccessEnded
            ? PhoneIntentErrors.AuthRequired.With($"Open Sindri to pair {name} again.")
            : PhoneIntentErrors.LinkFailed.With($"Couldn't connect to {name} right now.");
    }

    private Error CancellationError(string computerName, CancellationToken callerToken) =>
        callerToken.IsCancellationRequested
            ? PhoneIntentErrors.Cancelled.With(PhoneIntentErrors.Cancelled.Title)
            : _shutdownCts.IsCancellationRequested
                ? PhoneIntentErrors.Disposed.With(PhoneIntentErrors.Disposed.Title)
                : PhoneIntentErrors.Timeout.With($"{computerName} didn't respond in time.");

    private static bool IsTransientTransportError(Error error) =>
        string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal)
        || error.Kind is ErrorKind.Unavailable or ErrorKind.Timeout;

    private static string OutcomeOf<T>(Result<T> result) =>
        result.IsSuccess
            ? "ok"
            : string.Equals(result.Error.Code, PhoneIntentErrors.Cancelled.Code, StringComparison.Ordinal)
                ? "cancelled"
                : result.Error.Kind == ErrorKind.Timeout
                    ? "timeout"
                    : "error";

    private void Record(string intent, string phase, string outcome, long started, string? computerId)
    {
        var durationMs = (long)_ports.Clock.GetElapsedTime(started).TotalMilliseconds;
        _telemetry.Record(new IntentTelemetryEvent(intent, phase, outcome, Math.Max(0, durationMs), computerId));
    }

    private readonly record struct RunPlan(
        string IntentName,
        SavedComputer Saved,
        bool Multi,
        bool IsIdempotentRead,
        long Started,
        CancellationToken CallerToken);

    private sealed class NoOpLinkObserver : ILinkObserver
    {
        internal static NoOpLinkObserver Instance { get; } = new();

        public void Changed(ComputerId computer, LinkState state)
        {
        }
    }
}
