using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>A skill a column sends to its card's agent (issue 6782; docs/teams/linux/seams.md, "The skill of a column"). It holds no free text.</summary>
/// <param name="Card">The card that entered the column.</param>
/// <param name="Skill">The name of an installed skill, such as 'prChampion' or 'plugin:name'.</param>
/// <param name="Input">Which value of the card is the skill's argument.</param>
/// <param name="EventKey">One key wakes the card's agent once: 'column:&lt;column id&gt;:&lt;entry&gt;:&lt;try&gt;:&lt;position of the skill&gt;'.</param>
public sealed record ColumnSkill(BoardCardId Card, string Skill, ColumnSkillInput Input, string EventKey)
{
    /// <summary>With <see cref="ColumnSkillInput.Path"/> only: the name of the output an earlier skill reported.</summary>
    public string? Output { get; init; }

    /// <summary>The stay in the column the skill was planned for, as the card's entry number. A card that has another one by now gets nothing.</summary>
    public long? Stay { get; init; }

    /// <summary>The outcome words the agent may end the skill with (<see cref="ColumnOutcomes.Asked"/>); null for done, blocked and needs-answer.</summary>
    public IReadOnlyList<string>? Outcomes { get; init; }
}
