namespace Aw.Sindri.Core.Usage;

/// <summary>One usage window as Sindri answers it.</summary>
/// <param name="Name">'5h', 'weekly' or the window's length.</param>
/// <param name="UsedPct">The share used, 0 to 100; null once the window has started over, because nothing has read it since.</param>
/// <param name="ResetsAt">When the window starts over, or null when the provider didn't say.</param>
public sealed record UsageWindow(string Name, double? UsedPct, DateTimeOffset? ResetsAt);
