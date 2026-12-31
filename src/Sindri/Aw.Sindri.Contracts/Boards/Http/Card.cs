using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A card's merge switch and who set it.</summary>
/// <param name="Stage">The stage id.</param>
/// <param name="Merge">Who merges; <c>CardMerge.Me</c> by default.</param>
/// <param name="MergeSetBy">The person, session or Mate that set it; null while it is the default.</param>
public sealed record Card(StageId Stage, CardMerge Merge = CardMerge.Me, string? MergeSetBy = null);
