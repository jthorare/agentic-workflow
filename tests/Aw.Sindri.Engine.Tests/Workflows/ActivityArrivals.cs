using Microsoft.Extensions.Logging;
using Temporalio.Activities;
using Temporalio.Worker;
using Temporalio.Worker.Interceptors;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Tells a test when the worker gets an activity, before the pause's own wait sees it (issue 7119).</summary>
internal sealed class ActivityArrivals : IWorkerInterceptor
{
    private Expected? _next;
    private Expected? _last;

    /// <summary>Puts this in front of the worker's own interceptors.</summary>
    /// <param name="options">The worker's options.</param>
    public void Watch(TemporalWorkerOptions options) => options.Interceptors = [this, .. options.Interceptors ?? []];

    /// <summary>Runs <paramref name="then"/> when the next activity of <paramref name="type"/> arrives, before that activity goes on.</summary>
    /// <param name="type">The activity type.</param>
    /// <param name="then">What to do.</param>
    /// <returns>Completes once it was done.</returns>
    public Task Next(string type, Action then) => Expect(type, then, untilStop: false).Done.Task;

    /// <summary>Keeps the next activity of <paramref name="type"/> from going on until the worker cancels it, as when it got no thread before the stop.</summary>
    /// <param name="type">The activity type.</param>
    /// <returns>Completes once it arrived.</returns>
    public Task HoldNext(string type) => Expect(type, static () => { }, untilStop: true).Done.Task;

    /// <summary>
    /// Makes the worker's stop slow at one place: it tells the activities that it stops only after the one that <see cref="Next"/> waited for has ended.
    /// The SDK's core cancels that activity a moment before, so this is the order that a busy computer gives by chance.
    /// </summary>
    /// <param name="options">The worker's options.</param>
    /// <returns>Completes once a stop met this.</returns>
    public Task TellOfStopLate(TemporalWorkerOptions options)
    {
        var late = new LateNotice(options.LoggerFactory ?? throw new InvalidOperationException("the rig sets a logger"), this);
        options.LoggerFactory = late;
        return late.Met.Task;
    }

    /// <inheritdoc/>
    public ActivityInboundInterceptor InterceptActivity(ActivityInboundInterceptor nextInterceptor) => new Inbound(nextInterceptor, this);

    private Expected Expect(string type, Action then, bool untilStop)
    {
        var next = new Expected(type, then, untilStop);
        Volatile.Write(ref _last, next);
        Volatile.Write(ref _next, next);
        return next;
    }

    private Expected? Arrived(string type)
    {
        if (Volatile.Read(ref _next) is { } next && string.Equals(next.Type, type, StringComparison.Ordinal) && ReferenceEquals(Interlocked.CompareExchange(ref _next, value: null, next), next))
        {
            next.Then();
            next.Done.SetResult();
            return next;
        }

        return null;
    }

    private sealed record Expected(string Type, Action Then, bool UntilStop)
    {
        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Inbound(ActivityInboundInterceptor next, ActivityArrivals owner) : ActivityInboundInterceptor(next)
    {
        public override async Task<object?> ExecuteActivityAsync(ExecuteActivityInput input)
        {
            var expected = owner.Arrived(input.Activity.Name ?? string.Empty);
            if (expected is { UntilStop: true })
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ActivityExecutionContext.Current.CancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }

            try
            {
                return await base.ExecuteActivityAsync(input).ConfigureAwait(false);
            }
            finally
            {
                _ = expected?.Ended.TrySetResult();
            }
        }
    }

    // why: the SDK logs this line on the stopping thread, after the core began to cancel and before it sets the token that tells the activities of the stop
    private sealed class LateNotice(ILoggerFactory next, ActivityArrivals owner) : ILoggerFactory
    {
        private const string Line = "Beginning activity worker shutdown";

        public TaskCompletionSource Met { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ILogger CreateLogger(string categoryName) => new Writer(next.CreateLogger(categoryName), this);

        public void AddProvider(ILoggerProvider provider) => next.AddProvider(provider);

        public void Dispose()
        {
        }

        private void Saw(string line)
        {
            if (line.StartsWith(Line, StringComparison.Ordinal) && Volatile.Read(ref owner._last) is { } last && last.Ended.Task.Wait(TimeSpan.FromSeconds(30), CancellationToken.None))
            {
                _ = Met.TrySetResult();
            }
        }

        private sealed class Writer(ILogger next, LateNotice owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => next.BeginScope(state);

            public bool IsEnabled(LogLevel logLevel) => next.IsEnabled(logLevel);

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                next.Log(logLevel, eventId, state, exception, formatter);
                owner.Saw(formatter(state, exception));
            }
        }
    }
}
