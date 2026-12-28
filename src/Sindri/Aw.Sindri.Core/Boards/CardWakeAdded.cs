namespace Aw.Sindri.Core.Boards;

/// <summary>What keeping a message did.</summary>
/// <param name="Wake">The row.</param>
/// <param name="Known">True when the row was there before and nothing was kept.</param>
public sealed record CardWakeAdded(CardWake Wake, bool Known);
