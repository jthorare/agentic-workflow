namespace Aw.Sindri.Testing.Tunnel;

/// <summary>The start time every fake process carries.</summary>
public static class KnownMark
{
    /// <summary>Gets the start time.</summary>
    public static DateTimeOffset Started { get; } = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
}
