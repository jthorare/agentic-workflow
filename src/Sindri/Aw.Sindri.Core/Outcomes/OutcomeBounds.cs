namespace Aw.Sindri.Core.Outcomes;

/// <summary>What one count covers (issue 5262): a half-open UTC window of enrollment times and a fixed inclusive bound on the ledger sequence.</summary>
/// <param name="From">The window's start, included. UTC.</param>
/// <param name="To">The window's end, excluded. UTC.</param>
/// <param name="Cutoff">The last ledger sequence the count reads, included. Evidence above it waits for a count at a later cutoff.</param>
/// <param name="CutoffAt">The time of the event at <paramref name="Cutoff"/>. UTC. It stands in for 'now', so a count never reads the clock.</param>
public sealed record OutcomeBounds(DateTimeOffset From, DateTimeOffset To, long Cutoff, DateTimeOffset CutoffAt);
