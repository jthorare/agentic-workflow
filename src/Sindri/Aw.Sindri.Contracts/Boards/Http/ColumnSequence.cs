namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Where one stay of a card in a column stands in that column's skills (issue 6774).</summary>
/// <param name="Entry">The stay the sequence belongs to.</param>
/// <param name="Skills">The column's skills as they were when the card entered.</param>
/// <param name="Position">The skill that is current, from 1.</param>
/// <param name="Launch">The agent's launch the current skill was sent to; null before it is sent.</param>
/// <param name="Reported">What the agent said about the current skill; null while it has said nothing.</param>
public sealed record ColumnSequence(long Entry, IReadOnlyList<BoardColumnSkill> Skills, int Position = 1, string? Launch = null, ColumnReport? Reported = null)
{
    /// <summary>The queue id of the line that sent the current skill; it says which launch the line went to.</summary>
    public string Request { get; init; } = string.Empty;
}
