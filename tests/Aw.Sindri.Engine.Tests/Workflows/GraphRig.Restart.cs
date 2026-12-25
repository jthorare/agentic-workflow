using Aw.Sindri.Infrastructure.Workflows;
using Temporalio.Worker;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Stopping and starting Sindri under a run: the worker goes away and a new one takes the same task queue, while the server and the stores stay, as Temporal's database and the ledger do.</summary>
internal sealed partial class GraphRig
{
    /// <summary>A rig whose worker a test stops and starts again.</summary>
    /// <param name="agents">The agent runtime of 'run_agent' nodes.</param>
    /// <returns>The started rig.</returns>
    /// <remarks>why: its worker caches no workflow, since the time-skipping server keeps the next task of a cached one for the worker that is gone and never gives it to the new one.</remarks>
    public static Task<GraphRig> StartToRestartAsync(IAgentNodeRuntime agents) => StartAsync(agents, forEachLimits: null, restarts: true);

    /// <summary>Stops the worker and waits until it is gone. Calling it again does nothing.</summary>
    public async Task StopWorker()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        await _stop.CancelAsync();
        try
        {
            await _loop;
        }
        catch (OperationCanceledException)
        {
            // the worker stopped
        }

        _worker.Dispose();
        _stop.Dispose();
    }

    /// <summary>Starts a new worker after <see cref="StopWorker"/>.</summary>
    public void StartWorker()
    {
        _stop = new CancellationTokenSource();
        _worker = new TemporalWorker(Client, _options);
        _loop = _worker.ExecuteAsync(_stop.Token);
    }
}
