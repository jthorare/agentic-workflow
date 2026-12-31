namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Receives local latency and outcome telemetry for headless intents (feeds the &lt; 15s p95 ROI metric).</summary>
public interface IIntentTelemetry
{
    /// <summary>Records one completed headless intent phase.</summary>
    /// <param name="entry">The credential-free telemetry event.</param>
    public void Record(IntentTelemetryEvent entry);
}
