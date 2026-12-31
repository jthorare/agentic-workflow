using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>A resolved tracker issue title and source for auto-creating a board card.</summary>
/// <param name="Title">The human issue title from the tracker.</param>
/// <param name="Source">The card source identity for idempotent upsert.</param>
public sealed record IssueTitleMatch(string Title, BoardCardSource Source);
