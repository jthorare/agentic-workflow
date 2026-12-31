namespace Aw.Sindri.Contracts.Home;

/// <summary>How many rows Home holds per bucket.</summary>
/// <param name="NeedsYou">Open rows in needs you.</param>
/// <param name="Moving">Open rows in moving.</param>
/// <param name="Snoozed">Snoozed rows.</param>
/// <param name="Done">Done rows.</param>
/// <param name="Minion">Open rows in the minion queue; 0 from an older Sindri.</param>
public sealed record HomeCountsView(int NeedsYou, int Moving, int Snoozed, int Done, int Minion = 0);
