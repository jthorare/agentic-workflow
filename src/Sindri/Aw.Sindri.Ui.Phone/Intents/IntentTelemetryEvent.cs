namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Structured telemetry for one headless intent execution. Never carries credentials, tokens, or user prompt text.</summary>
/// <param name="Intent">The routed intent name (e.g. 'CheckNeedsYou').</param>
/// <param name="Phase">How the call reached Sindri ('leased', 'oneshot', 'local', or 'resolve').</param>
/// <param name="Outcome">Short stable outcome ('ok', 'foreground', 'timeout', 'cancelled', 'error').</param>
/// <param name="DurationMs">Elapsed wall duration in milliseconds.</param>
/// <param name="ComputerId">Target saved computer id, or null when unresolved.</param>
public sealed record IntentTelemetryEvent(
    string Intent,
    string Phase,
    string Outcome,
    long DurationMs,
    string? ComputerId = null);
