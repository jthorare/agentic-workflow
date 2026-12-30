using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>Port: starts an authenticated loopback-only OTLP/HTTP JSON receiver for workshop runs.</summary>
public interface IWorkshopOtelReceiver
{
    /// <summary>Starts a local OTLP receiver on '127.0.0.1' with a fresh bearer token and bounded span ring.</summary>
    /// <param name="cancellationToken">Cancels startup.</param>
    /// <returns>The live receiver handle, or an error if the listener could not bind.</returns>
    public ValueTask<Result<WorkshopOtelHandle>> Start(CancellationToken cancellationToken);
}
