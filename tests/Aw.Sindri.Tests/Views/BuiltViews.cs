using Aw.Sindri.Core.Views;
using Aw.Sindri.Host.Server;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Views;

/// <summary>
/// The one wait of a test host for its views. A fresh views.db is rebuilt on start, and until that ends a command that reads the views gets 503
/// (SND-API-010), so every fixture that starts the product host calls this before it hands the host to a test (#6500).
/// </summary>
internal static class BuiltViews
{
    private static readonly TimeSpan _limit = TimeSpan.FromSeconds(60);

    /// <summary>Waits until the views are built, then asserts that they didn't stall.</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes then.</returns>
    internal static async Task Wait(IServiceProvider services, CancellationToken ct)
    {
        _ = await services.GetRequiredService<Projector>().CatchUp(ct);
        var views = services.GetRequiredService<IProjectorStatus>();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_limit);
        while (views.Current is { Rebuilding: true } or { Starting: true })
        {
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, limit.Token);
        }

        Assert.False(views.Current.Stalled, $"the views stalled: {views.Current}");
    }
}
