using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card whose agent was at work when it ended with others.</summary>
/// <param name="Card">The card.</param>
/// <param name="Title">Its title.</param>
/// <param name="Launch">The launch that ended.</param>
internal sealed record EndedAgentCard(BoardCardId Card, string Title, LaunchId Launch);
