using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Events;

/// <summary>The brief of a column without a skill went to the card's agent, so no later text of the same stay brings it again (issue 6858).</summary>
/// <param name="Card">The card.</param>
/// <param name="Entry">The stay in the column.</param>
/// <param name="Launch">The agent's launch.</param>
public sealed record BoardColumnBriefSent(BoardCardId Card, long Entry, LaunchId Launch);
