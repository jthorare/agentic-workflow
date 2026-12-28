using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The line a column's rule sends as the rule reads now (issue 6782): a line that waited is never typed as it was kept.</summary>
internal sealed class CardColumnRule(IViewReader views, ColumnSkillLine skillLine)
{
    /// <summary>The line for the card's column, or null with why the column sends nothing any more.</summary>
    internal async ValueTask<Result<(string? Line, string Why)>> Now(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var listed = await views.List<BoardBindingRow>(ViewNames.BoardBindings, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var rule = Of(listed.Value, card);
        if (rule?.Skills is not [var first, ..] || rule.Paused)
        {
            return Nothing(rule is null ? "The column's skill was removed while it waited." : "The column's skill was paused while it waited.");
        }

        var line = await skillLine.Of(card, new ColumnSkill(card.Card.Id, first.Skill, first.Input, string.Empty) { Output = first.Output }, cancellationToken).ConfigureAwait(false);
        return line.IsError ? Refused(line.Error) : Results.Success<(string?, string)>((line.Value + ColumnSkills.Ask(first.Skill), string.Empty));
    }

    private static BoardBindingRow? Of(IReadOnlyList<BoardBindingRow> rules, BoardCardDetail card) =>
        rules.FirstOrDefault(b => b.Board == card.Card.Board && b is { Disabled: false, Skills.Count: > 0 }
            && string.Equals(b.Event, "enter", StringComparison.OrdinalIgnoreCase) && string.Equals(b.Column, card.Card.Column, StringComparison.OrdinalIgnoreCase));

    // a line that can't be built drops the waiting one; any other failure is the caller's
    private static Result<(string? Line, string Why)> Refused(Error error)
    {
        if (string.Equals(error.Code, SindriErrors.WakeSkillValue.Code, StringComparison.Ordinal))
        {
            return Nothing(CardRefusalWords.SkillValueMissing);
        }

        // why: the sentence for a missing skill names the skill and nothing of this computer
        return string.Equals(error.Code, SindriErrors.WakeSkillMissing.Code, StringComparison.Ordinal) ? Nothing(error.Message) : error;
    }

    private static Result<(string? Line, string Why)> Nothing(string why) => Results.Success<(string?, string)>((null, why));
}
