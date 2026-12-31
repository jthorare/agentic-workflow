using Aw.Sindri.Ui.Phone.Intents;

namespace Aw.Sindri.Ui.Phone.Tests.Intents;

/// <summary>Captures emitted <see cref="IntentTelemetryEvent"/> entries for unit assertions.</summary>
internal sealed class RecordingIntentTelemetry : IIntentTelemetry
{
    private readonly Lock _lock = new();
    private readonly List<IntentTelemetryEvent> _events = [];

    internal IReadOnlyList<IntentTelemetryEvent> Events
    {
        get
        {
            lock (_lock)
            {
                return [.. _events];
            }
        }
    }

    public void Record(IntentTelemetryEvent entry)
    {
        lock (_lock)
        {
            _events.Add(entry);
        }
    }
}
