using Aw.Sindri.Contracts.Routes;
using System.Text.Json.Nodes;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Mcp;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.StreamMcpCatalog;
using Aw.Sindri.Host.Executor;
using Microsoft.AspNetCore.Mvc;

namespace Aw.Sindri.Host.Mcp;

/// <summary>Push toolkit changes directly. Check the cached profile and local Executor metadata once per host while gateways are connected.</summary>
internal sealed class McpCatalogEvents(McpCatalogChanges catalog, IApprovedProfile profile, ExecutorSettings executor, TimeProvider clock) : IDisposable
{
    internal const string Path = SindriRoutes.McpCatalogStream;

    private readonly SemaphoreSlim _monitor = new(1, 1);

    // These samples belong to the host. A different connection can take the semaphore
    // between a change on disk and the next tick.
    private bool? _compact;
    private int? _executorStamp;

    public void Dispose() => _monitor.Dispose();

    internal static async Task Stream(
        HttpContext context,
        [FromServices] IService<StreamMcpCatalogRequest, StreamMcpCatalogResponse> service,
        [FromServices] McpCatalogEvents events,
        [FromServices] IHostApplicationLifetime lifetime)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
        var stream = await service.Handle(new StreamMcpCatalogRequest(), stop.Token).ConfigureAwait(false);
        if (stream.IsError)
        {
            await HttpResults.Problem(stream.Error).ExecuteAsync(context).ConfigureAwait(false);
            return;
        }

        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-store";
        var monitor = events.Monitor(stop.Token);
        try
        {
            await foreach (var (revision, reason) in stream.Value.Changes.WithCancellation(stop.Token).ConfigureAwait(false))
            {
                var frame = new JsonObject { ["revision"] = revision, ["reason"] = reason };
                await context.Response.WriteAsync("data: " + frame.ToJsonString() + "\n\n", stop.Token).ConfigureAwait(false);
                await context.Response.Body.FlushAsync(stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // A gateway disconnected or this host is draining for a restart.
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await monitor.ConfigureAwait(false);
        }
    }

    // Only one connected gateway checks the profile and Executor. When it leaves, the next takes over.
    private async Task Monitor(CancellationToken cancellationToken)
    {
        try
        {
            await _monitor.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await CheckChanges(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _ = _monitor.Release();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // No work remains for this connection.
        }
    }

    private async Task CheckChanges(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200), clock);
        do
        {
            var latest = await profile.Latest(stoppingToken).ConfigureAwait(false);
            var next = latest.IsSuccess && McpProfileSettings.IsCompact(latest.Value?.Profile.Mcp);
            if (_compact.HasValue && _compact.Value != next)
            {
                catalog.Publish("surface");
            }

            _compact = next;
            var stamp = ExecutorStamp();
            if (_executorStamp.HasValue && stamp != _executorStamp)
            {
                catalog.Publish("executor");
            }

            _executorStamp = stamp;
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    // Executor 2 records each deployment under apps-host/versions/<app>. Read directory timestamps only,
    // never app source, credentials or database files. server.json is replaced on a service restart.
    private int ExecutorStamp()
    {
        try
        {
            if (!File.Exists(executor.MarkerPath))
            {
                return 0;
            }

            var stamp = new HashCode();
            stamp.Add(File.GetLastWriteTimeUtc(executor.RegistrationPath));
            var versions = System.IO.Path.Combine(executor.DataDir, "apps-host", "versions");
            if (Directory.Exists(versions))
            {
                foreach (var folder in Directory.EnumerateDirectories(versions).Order(StringComparer.Ordinal))
                {
                    stamp.Add(folder, StringComparer.Ordinal);
                    stamp.Add(Directory.GetLastWriteTimeUtc(folder));
                }
            }

            return stamp.ToHashCode();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
