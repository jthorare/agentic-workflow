using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Asks what a press on a card's Merge would merge now.</summary>
/// <param name="Card">The card.</param>
public sealed record GetCardMergeRequest(string Card) : IQuery<GetCardMergeResponse>;
