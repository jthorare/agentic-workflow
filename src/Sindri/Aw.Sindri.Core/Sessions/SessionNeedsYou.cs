namespace Aw.Sindri.Core.Sessions;

/// <summary>Why a non-asking live session still needs the owner (#3082): limited (rank 1) or at the recycle mark (rank 2); asking is rank 0 on <see cref="SessionRow.State"/>.</summary>
/// <param name="Kind">'limited' or 'recycle'.</param>
/// <param name="Rank">Lower needs the owner sooner: 0 asking, 1 limited, 2 recycle.</param>
/// <param name="Reason">Plain words saying why (for example 'at 210k, recycle from a digest').</param>
public sealed record SessionNeedsYou(string Kind, int Rank, string Reason);
