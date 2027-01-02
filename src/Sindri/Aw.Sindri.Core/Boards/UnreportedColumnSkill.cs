using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Boards;

/// <summary>A skill that a column sent to a card's agent and that has no outcome yet.</summary>
/// <param name="Card">The card.</param>
/// <param name="Launch">The launch whose agent is to report it.</param>
/// <param name="Entry">The card's stay in the column.</param>
/// <param name="Position">The skill's place among the column's skills, from 1.</param>
/// <param name="Skill">The skill's name.</param>
/// <param name="Ask">The sentence that tells the agent how to report it.</param>
/// <param name="Sent">When its line went to the agent; null when that is not known.</param>
public sealed record UnreportedColumnSkill(BoardCardId Card, LaunchId Launch, long Entry, int Position, string Skill, string Ask, DateTimeOffset? Sent);
