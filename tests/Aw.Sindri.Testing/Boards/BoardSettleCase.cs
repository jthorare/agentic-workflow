namespace Aw.Sindri.Testing.Boards;

/// <summary>One card for <see cref="BoardSettlePortContract"/>, with one worktree, outside its board's last column.</summary>
/// <param name="Authorized">Whether the run may settle the card.</param>
/// <param name="Merged">Whether a stored record says the card's PR merged.</param>
/// <param name="HandsOff">Whether the card is hands-off.</param>
/// <param name="Dirty">Whether its worktree holds an uncommitted file.</param>
public sealed record BoardSettleCase(bool Authorized = true, bool Merged = true, bool HandsOff = false, bool Dirty = false);
