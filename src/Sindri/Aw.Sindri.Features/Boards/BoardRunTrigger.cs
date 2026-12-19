using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a board binding wrote into the trigger of the run it started.</summary>
/// <param name="Card">The card.</param>
/// <param name="Binding">The binding.</param>
/// <param name="BindingRevision">The binding's revision at the start.</param>
/// <param name="CardVersion">The card's version at the start; null for a run started before the trigger carried it.</param>
internal sealed record BoardRunTrigger(BoardCardId Card, BoardBindingId Binding, long BindingRevision, long? CardVersion);
