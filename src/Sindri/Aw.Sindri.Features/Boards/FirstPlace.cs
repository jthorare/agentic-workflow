using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Where a card's first agent works.</summary>
/// <param name="Item">The work item.</param>
/// <param name="Repo">The repo's name.</param>
/// <param name="Exists">True when the item is there already.</param>
internal sealed record FirstPlace(ItemId Item, RepoName Repo, bool Exists);
