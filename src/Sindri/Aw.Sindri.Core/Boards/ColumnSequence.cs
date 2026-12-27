using Aw.Kernel;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Boards;

/// <summary>Where one stay of a card in a column stands in that column's skills (issue 6774).</summary>
/// <param name="Entry">The stay the sequence belongs to.</param>
/// <param name="Skills">The column's skills as they were when the card entered.</param>
/// <param name="Position">The skill that is current, from 1.</param>
/// <param name="Launch">The agent's launch the current skill was sent to; null before it is sent.</param>
/// <param name="Reported">What the agent said about the current skill; null while it has said nothing.</param>
public sealed record ColumnSequence(long Entry, IReadOnlyList<BoardColumnSkill> Skills, int Position = 1, string? Launch = null, ColumnReport? Reported = null)
{
    /// <summary>The card's line, such as "2 of 3: review".</summary>
    /// <returns>The line.</returns>
    public string Line() => throw new NotSupportedException();

    /// <summary>The agent's report about the current skill.</summary>
    /// <param name="skill">The skill the agent names.</param>
    /// <param name="report">What it says.</param>
    /// <param name="launch">The caller's launch.</param>
    /// <param name="entry">The stay the card is in now.</param>
    /// <returns>The sequence with the report, or why it changes nothing.</returns>
    public Result<ColumnSequence> Finish(string skill, ColumnReport report, string launch, long entry) => throw new NotSupportedException();
}
