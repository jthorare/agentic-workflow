namespace Aw.Sindri.Core.Home;

/// <summary>How many rows Home holds per bucket (home spec §8).</summary>
/// <param name="NeedsYou">Open rows in needs you, the owner's queue only.</param>
/// <param name="Moving">Open rows in moving.</param>
/// <param name="Snoozed">Snoozed rows.</param>
/// <param name="Done">Done rows.</param>
/// <param name="Minion">Open rows in the minion queue; left out of the wire counts while there are none.</param>
public sealed record HomeCounts(int NeedsYou, int Moving, int Snoozed, int Done, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] int Minion = 0);
