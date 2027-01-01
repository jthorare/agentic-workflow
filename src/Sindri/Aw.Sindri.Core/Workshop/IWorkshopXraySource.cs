namespace Aw.Sindri.Core.Workshop;

/// <summary>Port: reads the live proxy traffic and OTLP correlator attached to a workshop run.</summary>
public interface IWorkshopXraySource
{
    /// <summary>Reads the telemetry snapshot for <paramref name="id"/>, or null when the run has no live telemetry.</summary>
    /// <param name="id">The run's id.</param>
    /// <returns>The telemetry snapshot, or null.</returns>
    public WorkshopRunTelemetry? ReadTelemetry(WorkshopRunId id);
}
