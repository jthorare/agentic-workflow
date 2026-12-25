using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card's merge permission after the change.</summary>
/// <param name="Card">The card.</param>
/// <param name="Permission">The permission now.</param>
public sealed record SetCardMergePermissionResponse(string Card, CardMergeRule Permission);
