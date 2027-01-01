using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Hands in a pack that the owner made and vouches for. The pack's text travels, never a path, so the service opens no file a caller names.</summary>
/// <param name="Card">The card.</param>
/// <param name="Pack">The 'evidence-pack/v1' file's text.</param>
/// <param name="OwnerAttest">True when the owner says the pack is true.</param>
public sealed record IngestProofPackRequest(string Card, string Pack, bool OwnerAttest = false) : ICommand<ProveFixResult>;
