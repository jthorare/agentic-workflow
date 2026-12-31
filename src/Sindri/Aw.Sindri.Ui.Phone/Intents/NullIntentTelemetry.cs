namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Default no-op telemetry sink when the caller does not attach an adapter.</summary>
internal sealed class NullIntentTelemetry : IIntentTelemetry
{
    internal static NullIntentTelemetry Instance { get; } = new();

    public void Record(IntentTelemetryEvent entry)
    {
    }
}
