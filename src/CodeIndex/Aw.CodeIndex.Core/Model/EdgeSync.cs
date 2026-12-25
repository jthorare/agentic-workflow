namespace Aw.CodeIndex.Core.Model;

/// <summary>What making the stored edges of a basis match a resolve cost.</summary>
/// <param name="Deleted">Rows removed.</param>
/// <param name="Inserted">Rows added.</param>
/// <param name="Updated">Rows that stayed and got a new candidate count.</param>
public sealed record EdgeSync(int Deleted, int Inserted, int Updated = 0);
