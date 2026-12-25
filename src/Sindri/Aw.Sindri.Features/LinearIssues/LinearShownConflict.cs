using Aw.Context.Core.Linear;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>What a conflict shows its caller of Linear's issue: the owner gets Linear's own text; an agent session gets the title and the description as Sindri's stored copy has them.</summary>
/// <param name="Linear">The issue to lay over the stored one.</param>
/// <param name="Fields">The differing fields.</param>
/// <param name="Shortened">The fields ('title', 'description') shown with less than Linear has, so that the shown text can't be sent as the opened value; null when there is none.</param>
internal sealed record LinearShownConflict(LinearIssueView Linear, IReadOnlyList<LinearFieldConflict> Fields, string? Shortened)
{
    /// <summary>Linear's own text.</summary>
    /// <param name="live">The issue as Linear has it now.</param>
    /// <param name="fields">The differing fields.</param>
    /// <returns>What to show.</returns>
    public static LinearShownConflict Raw(LinearIssueView live, IReadOnlyList<LinearFieldConflict> fields) => new(live, fields, Shortened: null);

    /// <summary>The cleaned copy of the title and the description.</summary>
    /// <param name="live">The issue as Linear has it now.</param>
    /// <param name="cleaned">The same issue through the ingest clean.</param>
    /// <param name="fields">The differing fields, with Linear's own values.</param>
    /// <returns>What to show.</returns>
    public static LinearShownConflict Cleaned(LinearIssueView live, LinearIssueView cleaned, IReadOnlyList<LinearFieldConflict> fields)
    {
        var shown = fields.Select(f => IsText(f.Field) ? f with { Linear = LinearChangeFields.Json(LinearChangeFields.Live(cleaned, f.Field)) } : f).ToList();
        var shortened = string.Join(" and ", fields.Select(static f => f.Field).Where(f => IsText(f) && !Same(f, live, cleaned)));
        return new LinearShownConflict(cleaned, shown, shortened.Length == 0 ? null : shortened);
    }

    private static bool IsText(string field) => string.Equals(field, LinearChangeFields.Title, StringComparison.Ordinal) || string.Equals(field, LinearChangeFields.Description, StringComparison.Ordinal);

    private static bool Same(string field, LinearIssueView live, LinearIssueView cleaned) =>
        LinearChangeFields.Same(LinearStoredCopy.Spelled(field, LinearChangeFields.Live(live, field)), LinearStoredCopy.Spelled(field, LinearChangeFields.Live(cleaned, field)));
}
