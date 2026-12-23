namespace Aw.Sindri.Ui.Api;

/// <summary>One usage window.</summary>
/// <param name="Name">'5h', 'weekly' or a length.</param>
/// <param name="UsedPct">The share used, 0 to 100.</param>
/// <param name="ResetsAt">When it starts over, or null.</param>
internal sealed record UsageWindowView(string Name, double UsedPct, DateTimeOffset? ResetsAt);
