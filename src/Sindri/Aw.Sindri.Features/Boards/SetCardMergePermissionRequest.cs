using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Sets one card's own merge permission. The owner's only, outside a mission.</summary>
/// <param name="Card">The card.</param>
/// <param name="Permission">'inherit', 'ask' or 'alone'.</param>
public sealed record SetCardMergePermissionRequest(string Card, CardMergeRule Permission) : ICommand<SetCardMergePermissionResponse>;
