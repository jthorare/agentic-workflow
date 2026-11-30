namespace Aw.Meta.Core.HookCosts;

/// <summary>One session's records, as the budget check read them.</summary>
/// <param name="Session">The session.</param>
/// <param name="Records">Its records.</param>
internal sealed record HookSessionRead(string Session, IReadOnlyList<HookCostRecord> Records);
