namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Timeout bounds for <see cref="PhoneIntentRunner"/> one-shot SSH dials and total headless intent execution.</summary>
internal sealed record IntentRunnerOptions
{
    /// <summary>Gets the default 12 s SSH connect / 15 s total deadline bounds (stays well inside Siri's ~30 s ceiling).</summary>
    internal static IntentRunnerOptions Default { get; } = new();

    /// <summary>Gets the maximum time allowed to open a one-shot SSH tunnel (default 12 seconds).</summary>
    internal TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(12);

    /// <summary>Gets the total deadline for one headless intent call including dial and HTTP round-trip (default 15 seconds).</summary>
    internal TimeSpan TotalDeadline { get; init; } = TimeSpan.FromSeconds(15);
}
