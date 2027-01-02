namespace Aw.Sindri.Contracts;

/// <summary>One usage window.</summary>
/// <param name="Name">'5h', 'weekly' or a length.</param>
/// <param name="UsedPct">The share used, 0 to 100; null once the window has started over.</param>
/// <param name="ResetsAt">When it starts over, or null.</param>
public sealed record UsageWindowView(string Name, double? UsedPct, DateTimeOffset? ResetsAt);
