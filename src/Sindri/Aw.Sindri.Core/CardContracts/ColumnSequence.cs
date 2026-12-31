using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.CardContracts;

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

    private string Current => Skills[Position - 1].Skill;

    /// <summary>The card's line, such as "2 of 3: review".</summary>
    /// <returns>The line.</returns>
    public string Line()
    {
        var said = Reported switch
        {
            null => string.Empty,
            ColumnReport.Done => " - done",
            ColumnReport.Blocked => " - blocked",
            ColumnReport.NeedsAnswer => " - needs your answer",
            ColumnReport.Findings or ColumnReport.Clean or ColumnReport.Ready or ColumnReport.Merged => " - " + ColumnOutcomes.Word(Reported.Value),
            _ => " - reported something this build does not know",
        };
        return string.Create(CultureInfo.InvariantCulture, $"{Position} of {Skills.Count}: {Current}{said}");
    }

    /// <summary>The agent's report about the current skill. Done is final; any other outcome gives way to a different, later one.</summary>
    /// <param name="skill">The skill the agent names.</param>
    /// <param name="report">What it says.</param>
    /// <param name="launch">The caller's launch.</param>
    /// <param name="entry">The stay the card is in now.</param>
    /// <returns>The sequence with the report, or why it changes nothing.</returns>
    public Result<ColumnSequence> Finish(string skill, ColumnReport report, string launch, long entry) =>
        Refusal(skill, report, launch, entry) is { } why ? SindriErrors.InvalidInput.With(why + "; nothing changed") : this with { Reported = report };

    private string? Refusal(string skill, ColumnReport report, string launch, long entry) => true switch
    {
        _ when entry != Entry => "the card moved on",
        _ when Launch is null => $"{Current} was not sent yet",
        _ when !string.Equals(Launch, launch, StringComparison.Ordinal) => "the skill was sent to another agent",
        _ when !string.Equals(skill, Current, StringComparison.Ordinal) => $"the column's current skill is {Current}",
        _ when Reported == ColumnReport.Done || Reported == report => $"{Current} was already reported",
        _ => null,
    };
}
