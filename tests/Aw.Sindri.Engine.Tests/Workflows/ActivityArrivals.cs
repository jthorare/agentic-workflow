using Temporalio.Worker;
using Temporalio.Worker.Interceptors;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Tells a test when the worker gets an activity, before the pause's own wait sees it (issue 7119).</summary>
internal sealed class ActivityArrivals : IWorkerInterceptor
{
    private Expected? _next;

    /// <summary>Puts this in front of the worker's own interceptors.</summary>
    /// <param name="options">The worker's options.</param>
    public void Watch(TemporalWorkerOptions options) => options.Interceptors = [this, .. options.Interceptors ?? []];

    /// <summary>Runs <paramref name="then"/> when the next activity of <paramref name="type"/> arrives, before that activity goes on.</summary>
    /// <param name="type">The activity type.</param>
    /// <param name="then">What to do.</param>
    /// <returns>Completes once it was done.</returns>
    public Task Next(string type, Action then)
    {
        var next = new Expected(type, then);
        Volatile.Write(ref _next, next);
        return next.Done.Task;
    }

    /// <inheritdoc/>
    public ActivityInboundInterceptor InterceptActivity(ActivityInboundInterceptor nextInterceptor) => new Inbound(nextInterceptor, this);

    private void Arrived(string type)
    {
        if (Volatile.Read(ref _next) is { } next && string.Equals(next.Type, type, StringComparison.Ordinal) && ReferenceEquals(Interlocked.CompareExchange(ref _next, value: null, next), next))
        {
            next.Then();
            next.Done.SetResult();
        }
    }

    private sealed record Expected(string Type, Action Then)
    {
        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Inbound(ActivityInboundInterceptor next, ActivityArrivals owner) : ActivityInboundInterceptor(next)
    {
        public override Task<object?> ExecuteActivityAsync(ExecuteActivityInput input)
        {
            owner.Arrived(input.Activity.Name ?? string.Empty);
            return base.ExecuteActivityAsync(input);
        }
    }
}
