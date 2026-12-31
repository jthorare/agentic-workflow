namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>The absolute window of a history read: changes and records since an instant (inclusive), the world as of another (inclusive).</summary>
/// <param name="Since">The earliest instant kept, or null.</param>
/// <param name="Before">The latest instant, or null for today.</param>
public sealed partial record HistoryWindow(DateTimeOffset? Since, DateTimeOffset? Before);
